// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;
using Avalonia.Animation.Easings;
using Avalonia.Rendering.Composition;
using Avalonia.Rendering.Composition.Animations;
using ReactiveUI.Avalonia;

namespace Aurena;

public partial class SplashWindow : ReactiveWindow<SplashWindowViewModel>
{
    public SplashWindow()
    {
        InitializeComponent();
        DataContext = new SplashWindowViewModel();
    }

    /// <summary>
    ///     Opens straight to full opacity instead of fading in. Shutting down uses it: the fade is half a
    ///     second, and a splash whose job is to be read before the UI thread blocks cannot spend that long
    ///     arriving.
    /// </summary>
    public void SuppressFade()
    {
        Transitions = null;
        ViewModel!.Opacity = 1;
    }

    /// <summary>
    ///     Puts the splash over a window instead of in the middle of the screen. Shutting down uses it: the
    ///     window is still there, and a splash reporting on what <i>that window</i> is doing belongs over it
    ///     — the same place an application puts a progress dialog. Start-up keeps the screen centre, where
    ///     there is no window yet for it to belong to.
    ///     <para>
    ///         Leaves the XAML's CenterScreen alone if the window is not in a state worth centring on, so a
    ///         minimised or not-yet-laid-out shell cannot place the splash somewhere off screen.
    ///     </para>
    /// </summary>
    public void CentreOn(Window owner)
    {
        if (!owner.IsVisible
            || owner.WindowState == WindowState.Minimized
            || owner.Bounds.Width <= 0
            || owner.Bounds.Height <= 0)
        {
            return;
        }

        // The frame, not the client area: Position is the frame's top-left, so measuring the owner by its
        // content would centre the splash against a box that starts lower than the point it is offset
        // from — measured, half a title bar (14px) too high. FrameSize is null until the platform has
        // answered, and Bounds is the honest fallback.
        var ownerBox = owner.FrameSize ?? owner.Bounds.Size;

        // Position is in physical pixels while Width/Height are DIPs, so both footprints have to be
        // scaled before one can be taken off the other. Same conversion WindowStatePersistence makes.
        var ownerSize = PixelSize.FromSize(ownerBox, owner.RenderScaling);
        var splashSize = PixelSize.FromSize(new Size(Width, Height), owner.RenderScaling);

        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint(
            owner.Position.X + ((ownerSize.Width - splashSize.Width) / 2),
            owner.Position.Y + ((ownerSize.Height - splashSize.Height) / 2));
    }

    public async Task FadeOutAsync()
    {
        ViewModel!.Opacity = 0;
        await Task.Delay(500);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        ViewModel!.Opacity = 1;
        StartSpinner();
    }

    /// <summary>
    ///     Turns the status ring from the compositor rather than from a XAML transition.
    ///     <para>
    ///         This is the only kind of animation that survives the shutdown it exists to cover. Closing the
    ///         main window detaches its logical tree on the UI thread — half a second to a second of solid
    ///         work that no managed code can break up — so anything driven by the dispatcher freezes
    ///         mid-turn, which is exactly the "it has hung" reading the splash is there to prevent. A
    ///         composition animation is evaluated on the render thread against a property the compositor
    ///         already owns, so it keeps turning while the UI thread is blocked.
    ///     </para>
    /// </summary>
    private void StartSpinner()
    {
        if (ElementComposition.GetElementVisual(Spinner) is not { } visual)
        {
            return;
        }

        // Rotation is about the visual's own origin, so without this the ring orbits the corner of its slot
        // rather than turning on the spot. Read from the declared size: the compositor has the visual, but
        // layout has not necessarily measured it by the time the window opens.
        visual.CenterPoint = new Vector3D(Spinner.Width / 2, Spinner.Height / 2, 0);

        var animation = visual.Compositor.CreateScalarKeyFrameAnimation();
        animation.Duration = TimeSpan.FromSeconds(1.4);
        animation.IterationBehavior = AnimationIterationBehavior.Forever;

        // Radians, and linear at both ends — an eased turn would read as stuttering once it loops.
        animation.InsertKeyFrame(0f, 0f, new LinearEasing());
        animation.InsertKeyFrame(1f, (float)(Math.PI * 2), new LinearEasing());

        visual.StartAnimation("RotationAngle", animation);
    }
}
