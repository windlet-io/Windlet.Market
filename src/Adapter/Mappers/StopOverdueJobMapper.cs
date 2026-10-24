using System.Text.Json;
using CloudEventData;
using Domain;
using Domain.Commands;
using Domain.Services;
using Evento;

namespace Adapter.Mappers;

/// <summary>StopOverdueJob, from the market's process manager: keyed by the order's id.</summary>
public class StopOverdueJobMapper
{
    public Uri Schema => new("stop-overdue-job/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => new("market", UriKind.RelativeOrAbsolute);
    private readonly List<string> _dataContentTypes = ["application/json", "application/cloudevents+json"];

    public Command Map(CloudEventRequest request)
    {
        Ensure.NotNull(request, nameof(request));
        if (!_dataContentTypes.Contains(request.DataContentType))
            throw new ArgumentException($"While running Map in '{nameof(StopOverdueJobMapper)}' I can't recognize the DataContentType:{request.DataContentType}");
        if (!request.DataSchema.Equals(Schema) || !request.Source.Equals(Source))
            throw new ArgumentException($"While running Map in '{nameof(StopOverdueJobMapper)}' I can't recognize the data (DataSchema:{request.DataSchema};Source:{request.Source})");
        var cmd = JsonSerializer.Deserialize<StopOverdueJob>(request.Data.ToString()!)
                  ?? throw new ArgumentException($"'{nameof(StopOverdueJobMapper)}' could not deserialize the payload");
        cmd.Metadata = new Dictionary<string, string>
        {
            {"$correlationId", cmd.CorrelationId},
            {"source", request.Source.ToString()},
            {"$applies", request.Time.ToString("O")},
            {"cloudrequest-id", request.Id},
            {"schema", request.DataSchema.ToString()},
            {"content-type", request.DataContentType},
            {"command-type", request.Type},
            {"tenant-id", cmd.TenantId}
        };
        return cmd;
    }
}
