using ProtoBuf;

namespace BookDB.Contracts;

/// <summary>One person on a book, by the id a browse query can be narrowed to and the name shown for them.</summary>
[ProtoContract]
public sealed class PersonRef
{
    [ProtoMember(1)] public int PersonId { get; set; }
    [ProtoMember(2)] public string Name { get; set; } = "";
}
