namespace PadinaKit.Tests;

public sealed class ChangelogTests
{
    [Fact]
    public void VersionsAreBoundedAndSortedWithTheFirstDuplicateAndNoReferences()
    {
        var log = new Changelog("""
            # Changelog

            ## [Unreleased]
            Work in progress.

            ## [v1.10.0] - 2026-01-02
            ### Fixed
            - A fix.

            ## [1.10] - 2026-01-01
            Duplicate.

            ## Development log
            Internal changes.

            ## [1.9]
            Old.

            ## [1.11]
            Future.

              [Unreleased]: https://example.com/compare
            [1.11]: https://example.com/releases
            """);
        Assert.True(log.IsVersioned);
        Assert.Equal(["1.11", "v1.10.0", "1.9"], log.Releases.Select(release => release.Version));
        Assert.Equal(new("v1.10.0", "2026-01-02", "### Fixed\n- A fix."),
            Assert.Single(log.Sections("1.9.0", "1.10-beta.1")));
        Assert.Equal("Future.", log.Releases[0].Body);
        Assert.Empty(log.Sections("1.10", "1.10.0"));
        Assert.Empty(log.Sections("NEXT", "1.11"));
    }

    [Fact]
    public void FencesKeepHeadingsInTheRightRelease()
    {
        var body = string.Join('\n', "~~~markdown", "## [50]", new string((char)96, 3), "## [60]", "~~~");
        var log = new Changelog($"## [2]\n{body}\n\n## [1]\nEarlier.");
        Assert.Equal(["2", "1"], log.Releases.Select(release => release.Version));
        Assert.Equal(body, log.Releases[0].Body);
    }

    [Fact]
    public void UnversionedNotesCanDescribeAnOfferButUnreleasedCanNeverDoSo()
    {
        var legacy = new Changelog("### Changed\r\n\r\n- Legacy notes.");
        Assert.False(legacy.IsVersioned);
        Assert.Equal(new("1.1", null, "### Changed\n\n- Legacy notes."), Assert.Single(legacy.Sections("1.0", "1.1")));

        var unreleased = new Changelog("## [Unreleased]\n- A draft.");
        Assert.True(unreleased.IsVersioned);
        Assert.Empty(unreleased.Sections("1.0", "1.1"));
    }
}
