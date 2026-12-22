// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
//
// The macOS half of Aurena's now-playing bridge: a flat C surface over MPNowPlayingInfoCenter and
// MPRemoteCommandCenter, built into Contents/MacOS as libAurenaMediaShim.dylib and called from
// MacNowPlayingBridge through one declared P/Invoke surface (MacMediaShim.cs).
//
// Why a shim rather than objc_msgSend interop: receiving a single button press through the Objective-C
// runtime from C# needs either a class defined at runtime (objc_allocateClassPair + class_addMethod +
// an [UnmanagedCallersOnly] function pointer) or a block literal built by hand — and one variadic
// DllImport of objc_msgSend silently misplaces arguments on arm64. A hundred lines of Objective-C is
// the cheaper and far more legible half of that trade.
//
// Two rules this file owns so no C# caller has to think about them:
//
//   * Every MediaPlayer call happens on the AppKit main thread. Callers may be on any thread (the
//     bridge is driven from a bus lane), so each entry point hops unless it is already there.
//   * Artwork is read and decoded on a background queue, never on the main thread — a cover on a
//     slow disk would otherwise stall the UI. A generation counter drops a load whose track has
//     already been replaced, so a slow image can never overwrite a newer one.

#import <AppKit/AppKit.h>
#import <Foundation/Foundation.h>
#import <MediaPlayer/MediaPlayer.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stdint.h>

// Command codes. Kept in step with MacMediaShim.CommandCode on the C# side, which maps them to
// NowPlayingCommand — deliberately its own numbering rather than a cast of the managed enum's
// ordinal, so reordering that enum cannot silently turn "next" into "stop".
enum {
    AurenaCommandPlay = 0,
    AurenaCommandPause = 1,
    AurenaCommandToggle = 2,
    AurenaCommandNext = 3,
    AurenaCommandPrevious = 4,
    AurenaCommandStop = 5,
    AurenaCommandSeek = 6
};

// Playback states, matching MacMediaShim.ShimState.
enum {
    AurenaStateStopped = 0,
    AurenaStatePlaying = 1,
    AurenaStatePaused = 2
};

typedef void (*AurenaCommandCallback)(int32_t command, double value);

void aurena_np_set_command_callback(AurenaCommandCallback callback);
void aurena_np_enable(bool acceptCommands);
void aurena_np_disable(void);
void aurena_np_set_track(const char *title, const char *collection, const char *artist,
                         int32_t trackNumber, double durationSeconds, const char *artworkPath);
void aurena_np_clear_track(void);
void aurena_np_set_state(int32_t state);
void aurena_np_set_anchor(double elapsedSeconds, double durationSeconds, bool isPlaying);

// ── State, all main-thread-owned except the callback ─────────────────────────────────────────────

// The dictionary we keep and re-assert. MPNowPlayingInfoCenter copies on assignment, so holding our
// own mutable copy is what lets an anchor update change two keys without restating the metadata.
static NSMutableDictionary *gInfo;
// (command, token) pairs, so every target added can be removed again. Empty means not listening.
static NSMutableArray *gTargets;
static BOOL gClaimed;
// Bumped whenever the track changes or the surface is released; an artwork load carrying a stale
// value is discarded rather than applied.
static _Atomic(int64_t) gTrackGeneration;
static _Atomic(AurenaCommandCallback) gCallback;

static void aurena_on_main(dispatch_block_t block) {
    if ([NSThread isMainThread]) {
        block();
    } else {
        dispatch_async(dispatch_get_main_queue(), block);
    }
}

static NSString *aurena_string(const char *value) {
    if (value == NULL || value[0] == '\0') {
        return nil;
    }
    return [NSString stringWithUTF8String:value];
}

// Main thread only.
static void aurena_push(void) {
    if (gClaimed) {
        [MPNowPlayingInfoCenter defaultCenter].nowPlayingInfo = gInfo;
    }
}

static void aurena_invoke(int32_t command, double value) {
    AurenaCommandCallback callback = atomic_load(&gCallback);
    if (callback != NULL) {
        callback(command, value);
    }
}

// ── Remote commands ──────────────────────────────────────────────────────────────────────────────

// Main thread only. Idempotent: a second call while already listening does nothing, which is what
// lets the managed side call enable() again just to change whether commands are accepted.
static void aurena_add_targets(void) {
    if (gTargets.count > 0) {
        return;
    }

    MPRemoteCommandCenter *centre = [MPRemoteCommandCenter sharedCommandCenter];
    gTargets = [NSMutableArray array];

    MPRemoteCommand *simple[] = {
        centre.playCommand, centre.pauseCommand, centre.togglePlayPauseCommand,
        centre.nextTrackCommand, centre.previousTrackCommand, centre.stopCommand
    };
    int32_t codes[] = {
        AurenaCommandPlay, AurenaCommandPause, AurenaCommandToggle,
        AurenaCommandNext, AurenaCommandPrevious, AurenaCommandStop
    };

    for (size_t i = 0; i < sizeof(codes) / sizeof(codes[0]); i++) {
        MPRemoteCommand *command = simple[i];
        int32_t code = codes[i];
        command.enabled = YES;
        id token = [command addTargetWithHandler:^MPRemoteCommandHandlerStatus(MPRemoteCommandEvent *event) {
            (void)event;
            aurena_invoke(code, 0);
            return MPRemoteCommandHandlerStatusSuccess;
        }];
        [gTargets addObject:@[command, token]];
    }

    // Seek is the one command carrying a payload: the position the user dragged the bar to.
    MPChangePlaybackPositionCommand *seek = centre.changePlaybackPositionCommand;
    seek.enabled = YES;
    id seekToken = [seek addTargetWithHandler:^MPRemoteCommandHandlerStatus(MPRemoteCommandEvent *event) {
        MPChangePlaybackPositionCommandEvent *position = (MPChangePlaybackPositionCommandEvent *)event;
        aurena_invoke(AurenaCommandSeek, position.positionTime);
        return MPRemoteCommandHandlerStatusSuccess;
    }];
    [gTargets addObject:@[seek, seekToken]];

    // Explicitly off, so the tile does not offer a control nothing is listening to. A button that
    // does nothing reads as the app having hung, which is worse than the button being absent.
    centre.skipForwardCommand.enabled = NO;
    centre.skipBackwardCommand.enabled = NO;
    centre.seekForwardCommand.enabled = NO;
    centre.seekBackwardCommand.enabled = NO;
    centre.changePlaybackRateCommand.enabled = NO;
    centre.changeRepeatModeCommand.enabled = NO;
    centre.changeShuffleModeCommand.enabled = NO;
    centre.likeCommand.enabled = NO;
    centre.dislikeCommand.enabled = NO;
    centre.bookmarkCommand.enabled = NO;
    centre.ratingCommand.enabled = NO;
}

// Main thread only. Both halves of letting go: without this, the surface keeps swallowing the media
// keys while showing nothing.
static void aurena_remove_targets(void) {
    for (NSArray *pair in gTargets) {
        [(MPRemoteCommand *)pair[0] removeTarget:pair[1]];
    }
    [gTargets removeAllObjects];
}

// ── Entry points ─────────────────────────────────────────────────────────────────────────────────

void aurena_np_set_command_callback(AurenaCommandCallback callback) {
    atomic_store(&gCallback, callback);
}

void aurena_np_enable(bool acceptCommands) {
    aurena_on_main(^{
        gClaimed = YES;
        if (gInfo == nil) {
            gInfo = [NSMutableDictionary dictionary];
        }

        // Saying what kind of media this is, always: it is what tells macOS the keys belong to an
        // audio player rather than a video one.
        gInfo[MPNowPlayingInfoPropertyMediaType] = @(MPNowPlayingInfoMediaTypeAudio);

        if (acceptCommands) {
            aurena_add_targets();
        } else {
            aurena_remove_targets();
        }

        aurena_push();
    });
}

void aurena_np_disable(void) {
    aurena_on_main(^{
        gClaimed = NO;
        // Anything still loading an image belongs to a surface we no longer hold.
        atomic_fetch_add(&gTrackGeneration, 1);
        aurena_remove_targets();
        [gInfo removeAllObjects];

        MPNowPlayingInfoCenter *centre = [MPNowPlayingInfoCenter defaultCenter];
        centre.nowPlayingInfo = nil;
        centre.playbackState = MPNowPlayingPlaybackStateStopped;
    });
}

// Main thread only.
static void aurena_apply_track(NSString *title, NSString *collection, NSString *artist,
                               int32_t trackNumber, double durationSeconds, NSImage *artwork) {
    if (gInfo == nil) {
        gInfo = [NSMutableDictionary dictionary];
    }

    gInfo[MPMediaItemPropertyTitle] = title ?: @"";
    gInfo[MPMediaItemPropertyAlbumTitle] = collection ?: @"";
    gInfo[MPMediaItemPropertyArtist] = artist ?: @"";
    gInfo[MPNowPlayingInfoPropertyMediaType] = @(MPNowPlayingInfoMediaTypeAudio);

    if (trackNumber > 0) {
        gInfo[MPMediaItemPropertyAlbumTrackNumber] = @(trackNumber);
    } else {
        [gInfo removeObjectForKey:MPMediaItemPropertyAlbumTrackNumber];
    }

    if (durationSeconds > 0) {
        gInfo[MPMediaItemPropertyPlaybackDuration] = @(durationSeconds);
    } else {
        [gInfo removeObjectForKey:MPMediaItemPropertyPlaybackDuration];
    }

    if (artwork != nil) {
        NSSize size = artwork.size;
        if (size.width <= 0 || size.height <= 0) {
            size = NSMakeSize(512, 512);
        }
        // The image is already decoded, so the request handler is a return rather than a load —
        // MediaPlayer may call it on any thread and at any time.
        gInfo[MPMediaItemPropertyArtwork] =
            [[MPMediaItemArtwork alloc] initWithBoundsSize:size requestHandler:^NSImage *(CGSize wanted) {
                (void)wanted;
                return artwork;
            }];
    } else {
        [gInfo removeObjectForKey:MPMediaItemPropertyArtwork];
    }

    aurena_push();
}

void aurena_np_set_track(const char *title, const char *collection, const char *artist,
                         int32_t trackNumber, double durationSeconds, const char *artworkPath) {
    NSString *titleValue = aurena_string(title);
    NSString *collectionValue = aurena_string(collection);
    NSString *artistValue = aurena_string(artist);
    NSString *path = aurena_string(artworkPath);

    int64_t generation = atomic_fetch_add(&gTrackGeneration, 1) + 1;

    if (path == nil) {
        aurena_on_main(^{
            if (atomic_load(&gTrackGeneration) == generation) {
                aurena_apply_track(titleValue, collectionValue, artistValue,
                                   trackNumber, durationSeconds, nil);
            }
        });
        return;
    }

    // Read and decode off the main thread; only the assignment below needs it.
    dispatch_async(dispatch_get_global_queue(QOS_CLASS_UTILITY, 0), ^{
        NSImage *artwork = [[NSImage alloc] initWithContentsOfFile:path];
        dispatch_async(dispatch_get_main_queue(), ^{
            // The track may have changed while the cover was being read. Applying it now would put
            // the previous album's art against the current title.
            if (atomic_load(&gTrackGeneration) == generation) {
                aurena_apply_track(titleValue, collectionValue, artistValue,
                                   trackNumber, durationSeconds, artwork);
            }
        });
    });
}

void aurena_np_clear_track(void) {
    atomic_fetch_add(&gTrackGeneration, 1);
    aurena_on_main(^{
        [gInfo removeAllObjects];
        aurena_push();
    });
}

void aurena_np_set_state(int32_t state) {
    aurena_on_main(^{
        MPNowPlayingInfoCenter *centre = [MPNowPlayingInfoCenter defaultCenter];
        switch (state) {
            case AurenaStatePlaying:
                centre.playbackState = MPNowPlayingPlaybackStatePlaying;
                break;
            case AurenaStatePaused:
                centre.playbackState = MPNowPlayingPlaybackStatePaused;
                break;
            default:
                centre.playbackState = MPNowPlayingPlaybackStateStopped;
                break;
        }
    });
}

void aurena_np_set_anchor(double elapsedSeconds, double durationSeconds, bool isPlaying) {
    aurena_on_main(^{
        if (gInfo == nil) {
            gInfo = [NSMutableDictionary dictionary];
        }

        gInfo[MPNowPlayingInfoPropertyElapsedPlaybackTime] = @(elapsedSeconds);
        if (durationSeconds > 0) {
            gInfo[MPMediaItemPropertyPlaybackDuration] = @(durationSeconds);
        }

        // The rate is what makes this an anchor rather than a reading: macOS runs the bar forward
        // from here on its own, which is why nothing pushes a position per tick.
        gInfo[MPNowPlayingInfoPropertyPlaybackRate] = @(isPlaying ? 1.0 : 0.0);
        gInfo[MPNowPlayingInfoPropertyDefaultPlaybackRate] = @(1.0);

        aurena_push();
    });
}
