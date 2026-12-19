using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using BookDB.Mobile.Localization;
using BookDB.Mobile.Platform;

namespace BookDB.Mobile.ViewModels;

/// <summary>One paragraph of the licence or the notices. A heading opens a package's entry in the notices.</summary>
public sealed record NoticeParagraph(string Text, bool IsHeading);

/// <summary>BookDB's licence, then the notices of every package the app carries, as the build put them into
/// the package. The notices run to hundreds of kilobytes, so they are paragraphs for a list that realizes only
/// what is on screen, not one block of text.</summary>
public sealed class LicensesViewModel : PageViewModel
{
    public LicensesViewModel(IPackagedFiles files)
    {
        var texts = new[] { IPackagedFiles.License, IPackagedFiles.ThirdPartyNotices }
            .Select(files.ReadText)
            .ToList();

        IsMissing = texts.Any(text => text is null);
        Paragraphs = texts.Where(text => text is not null).SelectMany(text => Split(text!)).ToList();
    }

    public override string Title => Resources.Licenses_Title;

    public IReadOnlyList<NoticeParagraph> Paragraphs { get; }

    /// <summary>A package built without one of the files: the page says so above whatever it does have.</summary>
    public bool IsMissing { get; }

    /// <summary>The notices mark each package's entry with the script's rule above its name; the rule is dropped
    /// and the lines under it become a heading, kept line by line. Any other text was wrapped by hand for a
    /// wider page, so its lines are joined into paragraphs the screen wraps again.</summary>
    private static IEnumerable<NoticeParagraph> Split(string text)
    {
        var blocks = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries);

        foreach (var block in blocks)
        {
            var lines = block.Split('\n').Select(line => line.TrimEnd()).Where(line => line.Length > 0).ToList();
            if (lines.Count == 0)
                continue;

            if (IsHeadingRule(lines[0]))
            {
                var kept = lines.Where(line => !IsHeadingRule(line)).Select(line => line.Trim()).ToList();
                if (kept.Count > 0)
                    yield return new NoticeParagraph(string.Join('\n', kept), IsHeading: true);
                continue;
            }

            foreach (var paragraph in JoinWrappedLines(lines))
                yield return new NoticeParagraph(paragraph, IsHeading: false);
        }
    }

    /// <summary>A line joins the paragraph above it unless a rule comes between, or it opens a list item or a
    /// copyright line, or it is indented deeper than the paragraph's own lines. Under a list marker the
    /// paragraph's lines are those aligned with the item's text, so an item wrapped with a hanging indent stays
    /// one paragraph. A rule only separates: wrapped on a narrow screen it would be rows of dashes.</summary>
    private static IEnumerable<string> JoinWrappedLines(IReadOnlyList<string> lines)
    {
        var current = new List<string>();
        var bodyIndent = 0;

        foreach (var line in lines)
        {
            var indent = line.Length - line.TrimStart().Length;
            var isRule = IsRule(line);
            var marker = ListMarker.Match(line);

            if (current.Count > 0 && (isRule || marker.Success || indent > bodyIndent || CopyrightLine.IsMatch(line)))
            {
                yield return string.Join(' ', current);
                current.Clear();
            }

            if (isRule)
                continue;

            if (current.Count == 0)
                bodyIndent = marker.Success ? marker.Length : indent;
            else
                bodyIndent = Math.Min(bodyIndent, indent);

            current.Add(line.Trim());
        }

        if (current.Count > 0)
            yield return string.Join(' ', current);
    }

    /// <summary>The rule collect-notices.ps1 prints above each package and section: a hundred '='. A package's
    /// own notices use shorter ones, which are only rules.</summary>
    private static bool IsHeadingRule(string line) => line.Length == 100 && line.All(character => character == '=');

    private static bool IsRule(string line)
    {
        var trimmed = line.Trim();
        return trimmed.Length >= 3 && "=-_*#~".Contains(trimmed[0], StringComparison.Ordinal)
            && trimmed.All(character => character == trimmed[0]);
    }

    /// <summary>A bullet, a number or letter with '.' or ')', a parenthesised one, or a Markdown heading's '#'s,
    /// each followed by a space; the match runs to where the item's text starts.</summary>
    private static readonly Regex ListMarker = new(
        @"^\s*(?:[-*+•]|\d{1,3}[.)]|\(\w{1,4}\)|[a-z][.)]|#{1,6})\s+", RegexOptions.CultureInvariant);

    /// <summary>A copyright holder's line. Capital C only: "the above copyright notice" wraps onto a line's
    /// start in most licences.</summary>
    private static readonly Regex CopyrightLine = new(
        @"^\s*(?:Copyright\b|©|\([cC]\)\s)", RegexOptions.CultureInvariant);
}
