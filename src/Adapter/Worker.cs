using System.Text.Json.Nodes;
using CloudEventData;
using Domain.Aggregates;
using Domain.Commands;
using Domain.Services;
using Evento;
using Microsoft.Extensions.Logging;

namespace Adapter;

/// <summary>
/// The seams the Worker needs from the host: the platform clock (the fallback when a command carries no `time`), how often a
/// node's unchanged readings are recorded, and who is told a node was heard (the clock's view). Defaults are production; tests pin them.
/// </summary>
public class WorkerOptions
{
    public Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;
    public TimeSpan ReadingsRecordEvery { get; set; } = TimeSpan.FromSeconds(60);
    public Action<string, DateTime> NodeHeard { get; set; } = (_, _) => { };
}

public class Worker
{
    private readonly IDomainRepository _domainRepository;
    private readonly ILogger _logger;
    private readonly WorkerOptions _options;
    private readonly SchemaCatalogue? _schemas;

    private readonly Dictionary<string, Func<CloudEventRequest, Command>> _deserializers = CreateDeserializersMapping();

    public Worker(IDomainRepository domainRepository, ILogger logger) : this(domainRepository, new WorkerOptions(), logger) { }

    /// <param name="schemas">The command catalogue every payload is validated against before it is mapped; null validates nothing (a test of the domain alone).</param>
    public Worker(IDomainRepository domainRepository, WorkerOptions options, ILogger logger, SchemaCatalogue? schemas = null)
    {
        _domainRepository = domainRepository;
        _options = options;
        _logger = logger;
        _schemas = schemas;
    }

    public void Process(CloudEventRequest cloudRequest)
    {
        // A message without a schema or a source is the MESSAGE's fault: refused by name, dead-lettered by the consumer.
        if (cloudRequest.DataSchema is null)
            throw new ArgumentException($"CloudRequest '{cloudRequest.Id}' has no DataSchema: send '<command>/1.0', e.g. 'run-job/1.0'.");
        if (cloudRequest.Source is null)
            throw new ArgumentException($"CloudRequest '{cloudRequest.Id}' has no Source: send 'market'.");

        if (!_deserializers.ContainsKey(cloudRequest.DataSchema.ToString()))
            throw new Exception($"I can't find a mapper for schema:'{cloudRequest.DataSchema}' source:'{cloudRequest.Source}'");

        // A payload the schema refuses is the MESSAGE's fault: refused by name, never mapped, dead-lettered by the consumer.
        if (_schemas?.Validate(cloudRequest.DataSchema.ToString(), cloudRequest.Data?.ToString() ?? "null") is { } refusal)
            throw new ArgumentException($"'{cloudRequest.DataSchema}' refused the payload of CloudRequest '{cloudRequest.Id}': {refusal}");

        var command = _deserializers[cloudRequest.DataSchema.ToString()](cloudRequest)
            ?? throw new Exception($"I received CloudRequest Type:'{cloudRequest.Type}' Source:'{cloudRequest.Source}' Schema:'{cloudRequest.DataSchema}' but I was unable to deserialize a Command out of it");

        var aggregate = command switch
        {
            RunJob runJob => Handle(runJob),
            StopJob stopJob => Handle(stopJob),
            RegisterNode registerNode => Handle(registerNode),
            RevokeNodeKey revokeNodeKey => Handle(revokeNodeKey),
            ReportReadings reportReadings => Handle(reportReadings),
            ReportFacts reportFacts => Handle(reportFacts),
            _ => throw new Exception($"Received CloudRequest Type:'{cloudRequest.Type}' Source:'{cloudRequest.Source}' Schema:'{cloudRequest.DataSchema}' but I can't find an available handler for it")
        };

        if (aggregate.UncommitedEvents().Any())
        {
            var events = aggregate.UncommitedEvents().ToList();
            _domainRepository.Save(aggregate);
            foreach (var evt in events)
                _logger.LogInformation("Handled '{Type}' AggregateId:'{Id}' [0]Resulted event:'{Event}'", cloudRequest.Type, aggregate.AggregateId, evt.GetType().Name);
        }
        else
            _logger.LogInformation("Handled CloudRequest Type:'{Type}' Source:'{Source}' Schema:'{Schema}' with no events to save", cloudRequest.Type, cloudRequest.Source, cloudRequest.DataSchema);
    }

    private static Dictionary<string, Func<CloudEventRequest, Command>> CreateDeserializersMapping()
    {
        var mappers = typeof(Worker).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.Namespace == "Adapter.Mappers")
            .ToList();
        var deserialisers = new Dictionary<string, Func<CloudEventRequest, Command>>();
        foreach (var mapper in mappers)
        {
            var instance = Activator.CreateInstance(mapper);
            var schemaField = mapper.GetProperty("Schema")?.GetValue(instance)?.ToString();
            var methodInfo = mapper.GetMethod("Map");
            // A mapper's refusal is thrown as it was made, naming the field: not wrapped by the reflection that called it.
            Command func(CloudEventRequest request)
            {
                try
                {
                    return (Command)methodInfo!.Invoke(instance, [request])!;
                }
                catch (System.Reflection.TargetInvocationException e) when (e.InnerException is not null)
                {
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                    throw;
                }
            }
            deserialisers.Add(schemaField!, func);
        }
        return deserialisers;
    }

    // ── Orders (Ordering) ─────────────────────────────────────────────────────

    /// <summary>A redelivered order (the id is an order's already) adds nothing: the aggregate refuses, logged as "no events".</summary>
    private IAggregate Handle(RunJob command)
    {
        var aggregate = TryGet<Ordering>(command.Metadata["$correlationId"]) ?? Ordering.Create();
        aggregate.Queue(command, _options.UtcNow());
        return aggregate;
    }

    private IAggregate Handle(StopJob command)
    {
        var aggregate = TryGet<Ordering>(command.Metadata["$correlationId"]);
        if (aggregate is null)
        {
            _logger.LogInformation("StopJob for an unknown order — ignored");
            return NoOp();
        }
        aggregate.StopByClient(command, _options.UtcNow());
        return aggregate;
    }

    // ── Nodes (Hosting) ───────────────────────────────────────────────────────

    private IAggregate Handle(RegisterNode command)
    {
        var id = command.Metadata["$correlationId"];
        var aggregate = TryGet<Hosting>(id) ?? Hosting.Create();
        aggregate.Register(command, id, _options.UtcNow());
        return aggregate;
    }

    private IAggregate Handle(RevokeNodeKey command)
    {
        var aggregate = TryGet<Hosting>(command.Metadata["$correlationId"]);
        if (aggregate is null)
        {
            _logger.LogInformation("RevokeNodeKey for an unknown node — ignored");
            return NoOp();
        }
        aggregate.RevokeKey(command, _options.UtcNow());
        return aggregate;
    }

    /// <summary>A report from a node that is not registered, or holds no key, records nothing and is not heard.</summary>
    private IAggregate Handle(ReportReadings command)
    {
        var aggregate = TryGet<Hosting>(command.Metadata["$correlationId"]);
        if (aggregate is null)
        {
            _logger.LogInformation("ReportReadings from an unknown node — ignored");
            return NoOp();
        }
        var now = _options.UtcNow();
        if (aggregate.Report(command, _options.ReadingsRecordEvery, now)) _options.NodeHeard(aggregate.AggregateId, now);
        return aggregate;
    }

    /// <summary>
    /// Each fact is recorded on its own order's stream, saved here, one by one: a redelivery after a crash between two saves records
    /// only the facts that were not (each is once per fact id). A fact names its order by data.order, data.job or correlationid,
    /// and gets the node's name as its data.peer when it gives none. A fact naming the platform as its source records nothing.
    /// </summary>
    private IAggregate Handle(ReportFacts command)
    {
        var nodeId = command.Metadata["$correlationId"];
        var node = TryGet<Hosting>(nodeId);
        if (node is null || !node.HoldsKey)
        {
            _logger.LogInformation("ReportFacts from an unknown node, or one that holds no key — ignored");
            return NoOp();
        }
        var now = _options.UtcNow();
        _options.NodeHeard(nodeId, now);
        foreach (var fact in (command.Facts ?? []).OfType<JsonObject>())
        {
            var type = Placement.Text(fact, "type");
            var factId = Placement.Text(fact, "id");
            var source = Placement.Text(fact, "source");
            if (type is null || factId is null || source is null || source.StartsWith("io.windlet", StringComparison.OrdinalIgnoreCase)) continue;
            var data = fact["data"] as JsonObject;
            var orderId = (data is null ? null : Placement.Text(data, "order") ?? Placement.Text(data, "job")) ?? Placement.Text(fact, "correlationid");
            if (orderId is null || TryGet<Ordering>(orderId) is not { } ordering) continue;
            var told = (JsonObject)fact.DeepClone();
            if (told["data"] is JsonObject d && d["peer"] is null) d["peer"] = command.Node;
            ordering.RecordFact(nodeId, factId, type, told.ToJsonString(), command.Metadata, now);
            if (!ordering.UncommitedEvents().Any()) continue;
            _domainRepository.Save(ordering);
            _logger.LogInformation("Handled '{Type}' AggregateId:'{Id}' [0]Resulted event:'NodeFactReportedV1' ({Fact})", command.Metadata["command-type"], orderId, type);
        }
        return NoOp();
    }

    private T? TryGet<T>(string id) where T : class, IAggregate, new()
    {
        try
        {
            return _domainRepository.GetById<T>(id);
        }
        catch (AggregateNotFoundException)
        {
            return null;
        }
    }

    /// <summary>An aggregate with nothing to save, so Process ACKs the message instead of throwing "no handler".</summary>
    private static IAggregate NoOp() => Ordering.Create();
}
