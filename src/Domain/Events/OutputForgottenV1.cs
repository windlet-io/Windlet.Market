namespace Domain.Events;

public class OutputForgottenV1 : Evento.Event
{
    public OutputForgottenV1(DateTime forgottenAt, IDictionary<string, string> metadata)
    {
        ForgottenAt = forgottenAt;
        Metadata = metadata;
    }

    public DateTime ForgottenAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
