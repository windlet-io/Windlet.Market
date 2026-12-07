namespace Domain.Events;

/// <summary>How long the order's output, and what it lands, is kept: its own value over the account's and the platform's (Windlet.Ui#248). Days counted from when it is stored (0 until it is deleted), or Until a moment; neither gives it back to theirs.</summary>
public class OutputKeepSetV1 : Evento.Event
{
    public OutputKeepSetV1(int? days, DateTime? until, DateTime setAt, IDictionary<string, string> metadata)
    {
        Days = days;
        Until = until;
        SetAt = setAt;
        Metadata = metadata;
    }

    public int? Days { get; }
    public DateTime? Until { get; }
    public DateTime SetAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
