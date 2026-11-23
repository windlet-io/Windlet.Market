using System.Text.Json;
using CloudEventData;
using Domain;
using Domain.Commands;
using Domain.Services;
using Evento;

namespace Adapter.Mappers;

/// <summary>MarkNodeActive, from the market's process manager: keyed by the account and the name (<see cref="NodeIds"/>).</summary>
public class MarkNodeActiveMapper
{
    public Uri Schema => new("mark-node-active/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => new("market", UriKind.RelativeOrAbsolute);
    private readonly List<string> _dataContentTypes = ["application/json", "application/cloudevents+json"];

    public Command Map(CloudEventRequest request)
    {
        Ensure.NotNull(request, nameof(request));
        if (!_dataContentTypes.Contains(request.DataContentType))
            throw new ArgumentException($"While running Map in '{nameof(MarkNodeActiveMapper)}' I can't recognize the DataContentType:{request.DataContentType}");
        if (!request.DataSchema.Equals(Schema) || !request.Source.Equals(Source))
            throw new ArgumentException($"While running Map in '{nameof(MarkNodeActiveMapper)}' I can't recognize the data (DataSchema:{request.DataSchema};Source:{request.Source})");
        var cmd = JsonSerializer.Deserialize<MarkNodeActive>(request.Data.ToString()!)
                  ?? throw new ArgumentException($"'{nameof(MarkNodeActiveMapper)}' could not deserialize the payload");
        cmd.Metadata = new Dictionary<string, string>
        {
            {"$correlationId", NodeIds.Of(cmd.TenantId, cmd.Node)},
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
