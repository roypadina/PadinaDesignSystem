using PadinaDesign;

namespace PadinaKit;

public sealed record NoticeHistoryApp
{
    public Func<NoticeEntry, NoticeLive> Live { get; init; } = _ => new();
    public Func<NoticeStep, string?> Words { get; init; } = _ => null;
    public Func<string, (PDIcon, PDMark)> Icon { get; init; } = _ => (PDGlyph.Bell, PDMark.Circle);
    public Func<int, string> Retention { get; init; } = NoticeDaysWords.Retention;
    public Action Reload { get; init; } = () => { };
}
