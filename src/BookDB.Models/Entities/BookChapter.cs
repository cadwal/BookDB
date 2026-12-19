using System.Collections.Generic;

namespace BookDB.Models.Entities;

public class BookChapter
{
    public int BookChapterId { get; set; }
    public int BookVolumeId { get; set; }
    public int ChapterNumber { get; set; }
    public string? Title { get; set; }
    public int? RatingId { get; set; }
    public bool Favorite { get; set; }
    public int ReadCount { get; set; }
    public string? Comments { get; set; }
    public string? MediaLink { get; set; }
    public BookVolume? Volume { get; set; }
    public Rating? Rating { get; set; }
    public ICollection<BookChapterContributor> Contributors { get; set; } = [];
}
