namespace Domain.Events;

public record ArchivedFile(string Path, long Bytes, long? Offset);
