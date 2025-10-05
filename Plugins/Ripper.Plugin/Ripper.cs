using Gst;
using Constants = Gst.Constants;

namespace Ripper.Plugin;

public class Ripper
    {
        private const string DefaultDevice = "/dev/cdrom"; // or "/dev/sr0"
        public void Rip()
        {
            // Initialize GStreamer
            Application.Init();
            
            var tracks = DetectCdAudioTracks(DefaultDevice);
            
            if (tracks.Count > 0)
            {
                Console.WriteLine($"Found {tracks.Count} audio tracks on CD:");
                foreach (var track in tracks)
                {
                    Console.WriteLine($"Track {track.TrackNumber}: Duration {track.Duration}");
                }
            }
            else
            {
                Console.WriteLine("No audio tracks found or no CD in drive.");
            }
        }
        
        private List<CDTrackInfo> DetectCdAudioTracks(string device)
        {
            var tracks = new List<CDTrackInfo>();
            
            // Create a cdparanoiasrc element
            var source = ElementFactory.Make("cdparanoiasrc", "source");
            if (source == null)
            {
                Console.WriteLine("Error: cdparanoiasrc element not found. Install gstreamer-plugins-base.");
                return tracks;
            }
            
            // Set the device property if needed (e.g., "/dev/cdrom")
            // source["device"] = "/dev/cdrom";
            
            // Create a fakesink (we don't need to play, just detect)
            var sink = ElementFactory.Make("fakesink", "sink");
            
            // Create pipeline
            var pipeline = new Pipeline("cd-pipeline");
            pipeline.Add(source, sink);
            source.Link(sink);
            
            // Get the track count
            source.SetState(State.Paused);
            
            // Wait for state change
            StateChangeReturn ret = source.GetState(out State state, out State pending, Constants.SECOND * 5);
            
            if (ret == StateChangeReturn.Success || ret == StateChangeReturn.Async)
            {
                    // Alternative: use track-count property
                    if (source["track-count"] is int trackCount)
                    {
                        Console.WriteLine($"Track count: {trackCount}");
                        
                        // Query each track's duration
                        for (int i = 1; i <= trackCount; i++)
                        {
                            source["track"] = i;
                            
                            long duration = 0;
                            if (source.QueryDuration(Format.Time, out duration))
                            {
                                var trackInfo = new CDTrackInfo
                                {
                                    TrackNumber = i,
                                    Duration = TimeSpan.FromTicks(duration / 100)
                                };
                                tracks.Add(trackInfo);
                            }
                        }
                    }
                
            }
            else
            {
                Console.WriteLine($"Failed to detect CD. State change returned: {ret}");
            }
            
            // Cleanup
            pipeline.SetState(State.Null);
            
            return tracks;
        }
    }
    
   


class CDTrackInfo
{
    public int TrackNumber { get; set; }
    public TimeSpan Duration { get; set; }
    public TimeSpan StartTime { get; set; }
}