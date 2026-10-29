using System.Text.Json;
using CloudEventData;
using Domain;
using Domain.Commands;
using Domain.Services;
using Evento;

namespace Adapter.Mappers;

public class StoreJobOutputMapper
{
    public Uri Schema => new("store-job-output/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => new("market", UriKind.RelativeOrAbsolute);
    private readonly List<string> _dataContentTypes = ["application/json", "application/cloudevents+json"];

    public Command Map(CloudEventRequest request)
    {
        Ensure.NotNull(request, nameof(request));
        if (!_dataContentTypes.Contains(request.DataContentType))
            throw new ArgumentException($"While running Map in '{nameof(StoreJobOutputMapper)}' I can't recognize the DataContentType:{request.DataContentType}");
        if (!request.DataSchema.Equals(Schema) || !request.Source.Equals(Source))
            throw new ArgumentException($"While running Map in '{nameof(StoreJobOutputMapper)}' I can't recognize the data (DataSchema:{request.DataSchema};Source:{request.Source})");
        var cmd = JsonSerializer.Deserialize<StoreJobOutput>(request.Data.ToString()!)
                  ?? throw new ArgumentException($"'{nameof(StoreJobOutputMapper)}' could not deserialize the payload");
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
