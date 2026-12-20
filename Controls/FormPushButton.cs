using System;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace KillerPDF.Controls
{
    /// <summary>
    /// The hit area over a form's push button, which the page draws itself. A click, Enter or Space
    /// presses it, and a screen reader finds a Button with the Invoke pattern. Without something to do
    /// it is only there for the Form Field tool to pick up.
    /// </summary>
    internal sealed class FormPushButton : ContentControl
    {
        private readonly Action? _press;
        private bool _down;

        internal FormPushButton(Action? press)
        {
            _press = press;
            Content = new Border { Background = Brushes.Transparent };
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            VerticalContentAlignment = VerticalAlignment.Stretch;
            Focusable = press is not null;
            IsTabStop = press is not null;
            Cursor = press is null ? Cursors.Arrow : Cursors.Hand;
        }

        internal string FieldName { get; init; } = string.Empty;

        internal bool CanPress => _press is not null;

        internal void Press() => _press?.Invoke();

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (e.Handled || _press is null) return;
            Focus();
            _down = this.CaptureMouse();
            e.Handled = true;
        }

        // As any button does: letting go somewhere else takes the press back.
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (!_down) return;
            _down = false;
            this.ReleaseMouseCapture();
            e.Handled = true;
            // The viewer gives the button the field's size, and the Form Field tool changes it the same way.
            if (new Rect(0, 0, Width, Height).Contains(e.GetPosition(this))) Press();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || _press is null || e.Key is not (Key.Space or Key.Enter)) return;
            e.Handled = true;
            // A key held down presses once.
            if (!e.IsRepeat) Press();
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(FormPushButton owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider
        {
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

            protected override string GetClassNameCore() => "Button";

            protected override bool IsKeyboardFocusableCore() => ((FormPushButton)Owner).CanPress;

            public override object? GetPattern(PatternInterface patternInterface) =>
                patternInterface == PatternInterface.Invoke
                    ? ((FormPushButton)Owner).CanPress ? this : null
                    : base.GetPattern(patternInterface);

            public void Invoke() => ((FormPushButton)Owner).Press();
        }
    }
}
