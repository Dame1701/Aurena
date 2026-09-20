Opening Aurena for the first time
=================================

Aurena is free software and is not signed with a paid Apple Developer ID, so
the first time you open it macOS will say it cannot verify the developer:

    "Apple could not verify Aurena is free of malware that may harm your Mac
     or compromise your privacy."

That is macOS telling you it does not know who published the app. Here is how
to open it:

  1. Drag  Aurena.app  onto the  Applications  folder in this window.

  2. Open your Applications folder, RIGHT-CLICK (or Control-click) Aurena,
     and choose  Open  from the menu.

  3. In the dialogue that appears, click  Open  again.

You only need to do this once. After that, Aurena opens like any other app.

Why right-click? Double-clicking an unverified app only offers "Done". Opening
it from the right-click menu is what adds the "Open" button that lets you
through. It is a standard macOS step for free and open-source software.


If macOS says the app is "damaged"
----------------------------------

It is not damaged, and this should not happen with this build. If you do see
it, the download was most likely incomplete or altered in transit — delete the
app and the .dmg, download again, and repeat the steps above.

As a last resort you can clear the quarantine flag yourself. Open the Terminal
app (Applications > Utilities > Terminal), paste this line, and press Return:

    xattr -dr com.apple.quarantine /Applications/Aurena.app

Then open Aurena normally.
