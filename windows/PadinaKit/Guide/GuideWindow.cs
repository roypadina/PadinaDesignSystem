using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using PadinaDesign;

namespace PadinaKit;

internal sealed class GuideWindow : PDWindow
{
    internal GuideWindow(string title, string appName, IReadOnlyList<GuidePage> pages, GuideLabel[] labels, int index,
        bool isNews, Action releaseNotes, Action<string> showInGuide, GuideSummary? summary = null)
        : this(title, new GuideView(appName, pages, labels, index, isNews, releaseNotes, showInGuide, summary)) { }

    private GuideWindow(string title, GuideView view) : base(title, view, GuideView.PageWidth)
    {
        View = view;
        View.CloseRequested += CloseByUser;
        Loaded += (_, _) => View.FocusNext();
        SourceInitialized += (_, _) =>
            ((HwndSource)PresentationSource.FromVisual(this)!).AddHook(SystemCommand);
    }

    internal GuideView View { get; }
    internal bool ClosedByUser { get; private set; }

    private void CloseByUser()
    {
        ClosedByUser = true;
        Close();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (!e.Handled) e.Handled = HandleKey(e.Key, Keyboard.Modifiers);
        base.OnPreviewKeyDown(e);
    }

    internal bool HandleKey(Key key, ModifierKeys modifiers)
    {
        if (modifiers == ModifierKeys.None)
        {
            switch (key)
            {
                case Key.Left: View.GoTo(View.Index - 1); return true;
                case Key.Right: View.GoTo(View.Index + 1); return true;
                case Key.Escape: CloseByUser(); return true;
            }
        }
        if (key != Key.W || modifiers != ModifierKeys.Control) return false;
        CloseByUser();
        return true;
    }

    // The title bar and Alt+F4 use a system command. Application shutdown calls Close directly.
    private nint SystemCommand(nint hwnd, int message, nint command, nint parameter, ref bool handled)
    {
        const int wmSysCommand = 0x0112, scClose = 0xF060;
        if (message == wmSysCommand && (command & 0xfff0) == scClose)
        {
            handled = true;
            CloseByUser();
        }
        return 0;
    }
}
