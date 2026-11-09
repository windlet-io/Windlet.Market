using System.Text.Json;
using CloudEventData;
using Domain;
using Domain.Commands;
using Domain.Services;
using Evento;

namespace Adapter.Mappers;

/// <summary>One of a node's settings: keyed by its account and name.</summary>
public class SetNodeSettingMapper
{
    public Uri Schema => new("set-node-setting/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => new("market", UriKind.RelativeOrAbsolute);
    private readonly List<string> _dataContentTypes = ["application/json", "application/cloudevents+json"];

    public Command Map(CloudEventRequest request)
    {
        Ensure.NotNull(request, nameof(request));
        if (!_dataContentTypes.Contains(request.DataContentType))
            throw new ArgumentException($"While running Map in '{nameof(SetNodeSettingMapper)}' I can't recognize the DataContentType:{request.DataContentType}");
        if (!request.DataSchema.Equals(Schema) || !request.Source.Equals(Source))
            throw new ArgumentException($"While running Map in '{nameof(SetNodeSettingMapper)}' I can't recognize the data (DataSchema:{request.DataSchema};Source:{request.Source})");
        var cmd = JsonSerializer.Deserialize<SetNodeSetting>(request.Data.ToString()!)
                  ?? throw new ArgumentException($"'{nameof(SetNodeSettingMapper)}' could not deserialize the payload");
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
