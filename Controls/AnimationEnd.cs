using System;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace KillerPDF.Controls
{
    /// <summary>What an animation leaves to do when it's over: hide a card, close a dialog, let the next one start.</summary>
    internal static class AnimationEnd
    {
        /// <summary>Has done run once the animation is over, never inside this call. Say it right before the animation begins.</summary>
        /// <remarks>With animations off the animation has no length, and one that begins right after another on the same part may
        /// never raise Completed: a card closed as it opened stayed over the window unseen and took its clicks.</remarks>
        internal static void WhenOver(AnimationTimeline anim, Action done)
        {
            if (Anim.Enabled) anim.Completed += (_, _) => done();
            else Dispatcher.CurrentDispatcher.BeginInvoke(done);
        }
    }
}
