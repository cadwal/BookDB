using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BookDB.Desktop.Localization;
using BookDB.Models.Entities;

namespace BookDB.Desktop.Books;

/// <summary>One volume on the Full Details window's read-only Contents tab, with its chapters.</summary>
public sealed class BookContentsVolumeViewModel
{
    public string Heading { get; init; } = string.Empty;
    public IReadOnlyList<BookContentsChapterViewModel> Chapters { get; init; } = [];

    public static BookContentsVolumeViewModel FromVolume(BookVolume volume) => new()
    {
        Heading = string.IsNullOrEmpty(volume.Title)
            ? string.Format(CultureInfo.CurrentCulture, Resources.Contents_Volume, volume.VolumeNumber)
            : string.Format(CultureInfo.CurrentCulture, Resources.Contents_VolumeWithTitle, volume.VolumeNumber, volume.Title),
        Chapters = volume.Chapters.Select(BookContentsChapterViewModel.FromChapter).ToList(),
    };
}

/// <summary>A chapter's number, title and people, each person with their role.</summary>
public sealed class BookContentsChapterViewModel
{
    public string Number { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string People { get; init; } = string.Empty;

    public static BookContentsChapterViewModel FromChapter(BookChapter chapter) => new()
    {
        Number = chapter.ChapterNumber.ToString(CultureInfo.CurrentCulture),
        Title = chapter.Title ?? string.Empty,
        People = string.Join(", ", chapter.Contributors.Select(link => string.Format(
            CultureInfo.CurrentCulture,
            Resources.Contents_PersonWithRole,
            link.Person?.DisplayName,
            RoleName(link.ContributorRole)))),
    };

    private static string RoleName(ContributorRole? role) =>
        role?.ResourceKey is { Length: > 0 } key
            ? Resources.ResourceManager.GetString(key, CultureInfo.CurrentUICulture) ?? role.DisplayName
            : role?.DisplayName ?? string.Empty;
}
