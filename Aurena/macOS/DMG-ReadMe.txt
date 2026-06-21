Opening Aurena for the first time
=================================

Aurena is not signed with an Apple Developer ID, so the first time you open it
macOS Gatekeeper will block it with a message like:

    "Aurena is damaged and can't be opened. You should move it to the Trash."

The app is NOT damaged. macOS just refuses to verify an app it didn't get from
the App Store or a registered developer. Here is how to open it:

  1. Drag  Aurena.app  onto the  Applications  folder in this window.

  2. Open the Terminal app (Applications > Utilities > Terminal) and run this
     single line, then press Return:

         xattr -dr com.apple.quarantine /Applications/Aurena.app

  3. Open Aurena normally, from Applications or Launchpad.

You only need to do step 2 once. After that, Aurena opens like any other app.

Tip: in this Read Me you can select the command line, copy it (Cmd-C), then
paste it into Terminal (Cmd-V) so you don't have to type it.
