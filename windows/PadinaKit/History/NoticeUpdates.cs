using PadinaDesign;

namespace PadinaKit;

/// <summary>Records the update notice's actual presentation and the user's answers.</summary>
public static class NoticeUpdates
{
    public static IDisposable Record(NoticeHistory history, Updater updater) => new Recording(history, updater);

    public static NoticeLive Live(NoticeEntry entry, Updater updater)
    {
        if (entry.Kind != "update" || !entry.Refs.TryGetValue("version", out var version) || version != updater.OfferedVersion)
            return new();
        return new([new("whats-new", "What's New…", () => _ = updater.ShowUpdate(version), PDGlyph.Download,
            "Open the update window", Prominent: true, Stamp: version)], Showing: updater.IsNoticeShowing(version));
    }

    public static string? Words(NoticeStep step) => step.Code switch
    {
        "updateShown" when step.What == NoticeWhat.ShownAgain => "Update notification shown again",
        "updateShown" => "Update notification shown",
        "updateClosed" => "You closed the update notification",
        "updateLater" => NoticeWords.Sentence(step with { Code = null }),
        "updateOpened" => "You opened What's New",
        _ => null
    };

    public static (PDIcon, PDMark) Icon(string kind) =>
        (kind == "update" ? PDGlyph.Download : PDGlyph.Bell, PDMark.Circle);

    private sealed class Recording : IDisposable
    {
        private readonly NoticeHistory history;
        private readonly Updater updater;

        internal Recording(NoticeHistory history, Updater updater)
        {
            (this.history, this.updater) = (history, updater);
            updater.NoticeObserved += Record;
        }

        private void Record(Updater.NoticeObservation observed)
        {
            var version = observed.Version;
            var id = NoticeHistory.Id("update@" + version);
            if (observed.Action == Updater.NoticeAction.Shown)
            {
                history.Present(new NoticeEntry
                {
                    Id = id, Kind = "update", Title = $"Version {version} is ready",
                    Refs = new Dictionary<string, string> { ["version"] = version }
                }, "updateShown", at: observed.At);
                return;
            }
            var (what, code) = observed.Action switch
            {
                Updater.NoticeAction.Closed => (NoticeWhat.Closed, "updateClosed"),
                Updater.NoticeAction.Later => (NoticeWhat.Snoozed, "updateLater"),
                _ => (NoticeWhat.Acted, "updateOpened")
            };
            history.Step(id, new(observed.At, what, NoticeWho.You, code, Until: observed.Until));
        }

        public void Dispose() => updater.NoticeObserved -= Record;
    }
}
