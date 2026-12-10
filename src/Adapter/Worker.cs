using System.Text.Json.Nodes;
using CloudEventData;
using Domain.Aggregates;
using Domain.Commands;
using Domain.Services;
using Evento;
using Microsoft.Extensions.Logging;

namespace Adapter;

/// <summary>The seam the Worker needs from the host: the platform clock (the fallback when a command carries no `time`). Tests pin it.</summary>
public class WorkerOptions
{
    public Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;
}

public class Worker
{
    private readonly IDomainRepository _domainRepository;
    private readonly ILogger _logger;
    private readonly WorkerOptions _options;
    private readonly SchemaCatalogue? _schemas;

    private readonly Dictionary<string, Func<CloudEventRequest, Command>> _deserializers = CreateDeserializersMapping();

    /// <summary>The readings an older edge sent to the market's queue: dropped on arrival (<see cref="Process"/>).</summary>
    public const string RetiredReadingsSchema = "report-readings/1.0";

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

        // A node's readings are telemetry (Windlet.Telemetry), never a command here; an edge older than this market still sends
        // them until it is replaced, and they are dropped, not dead-lettered: nothing about the message is wrong.
        if (cloudRequest.DataSchema.ToString() == RetiredReadingsSchema)
        {
            _logger.LogDebug("'{Schema}' dropped: a node's readings are Windlet.Telemetry's", RetiredReadingsSchema);
            return;
        }

        if (!_deserializers.ContainsKey(cloudRequest.DataSchema.ToString()))
            throw new Exception($"I can't find a mapper for schema:'{cloudRequest.DataSchema}' source:'{cloudRequest.Source}'");

        // Who sent it is the edge's, on every command and declared by no schema: lifted into the command's metadata (Windlet.Ui#48).
        var sender = Sender.Lift(cloudRequest);

        // A payload the schema refuses is the MESSAGE's fault: refused by name, never mapped, dead-lettered by the consumer.
        if (_schemas?.Validate(cloudRequest.DataSchema.ToString(), cloudRequest.Data?.ToString() ?? "null") is { } refusal)
            throw new ArgumentException($"'{cloudRequest.DataSchema}' refused the payload of CloudRequest '{cloudRequest.Id}': {refusal}");

        var command = _deserializers[cloudRequest.DataSchema.ToString()](cloudRequest)
            ?? throw new Exception($"I received CloudRequest Type:'{cloudRequest.Type}' Source:'{cloudRequest.Source}' Schema:'{cloudRequest.DataSchema}' but I was unable to deserialize a Command out of it");
        Sender.Record(command, sender);

        var aggregate = command switch
        {
            RunJob runJob => Handle(runJob),
            StopJob stopJob => Handle(stopJob),
            PlaceJob placeJob => OnOrder(placeJob.CorrelationId, nameof(PlaceJob), o => o.Place(placeJob, _options.UtcNow())),
            FailJob failJob => OnOrder(failJob.CorrelationId, nameof(FailJob), o => o.Fail(failJob, _options.UtcNow())),
            StopOverdueJob stopOverdue => OnOrder(stopOverdue.CorrelationId, nameof(StopOverdueJob), o => o.StopOverdue(stopOverdue, _options.UtcNow())),
            EndUnconfirmedStop endStop => OnOrder(endStop.CorrelationId, nameof(EndUnconfirmedStop), o => o.EndUnconfirmedStop(endStop, _options.UtcNow())),
            StoreJobOutput store => OnOrder(store.CorrelationId, nameof(StoreJobOutput), o => o.StoreOutput(store, _options.UtcNow())),
            LandJobResult land => OnOrder(land.CorrelationId, nameof(LandJobResult), o => o.LandResult(land, _options.UtcNow())),
            FailJobOutput failOutput => OnOrder(failOutput.CorrelationId, nameof(FailJobOutput), o => o.FailOutput(failOutput, _options.UtcNow())),
            ForgetJobOutput forget => OnOrder(forget.CorrelationId, nameof(ForgetJobOutput), o => o.ForgetOutput(forget, _options.UtcNow())),
            SetJobOutputKeep keep => OnOrder(keep.CorrelationId, nameof(SetJobOutputKeep), o => o.SetOutputKeep(keep, _options.UtcNow())),
            SetJobOutputName name => OnOrder(name.CorrelationId, nameof(SetJobOutputName), o => o.NameOutputFile(name, _options.UtcNow())),
            RecordOrderResults results => OnOrder(results.CorrelationId, nameof(RecordOrderResults), o => o.SetResults(results, _options.UtcNow())),
            ExpireJobOutput expire => OnOrder(expire.CorrelationId, nameof(ExpireJobOutput), o => o.ExpireOutput(expire, _options.UtcNow())),
            RegisterNode registerNode => Handle(registerNode),
            RevokeNodeKey revokeNodeKey => Handle(revokeNodeKey),
            MarkNodeUp markUp => OnNode(markUp.Metadata["$correlationId"], nameof(MarkNodeUp), n => n.MarkUp(markUp, _options.UtcNow())),
            MarkNodeLost markLost => OnNode(markLost.Metadata["$correlationId"], nameof(MarkNodeLost), n => n.MarkLost(markLost, _options.UtcNow())),
            MarkNodeIdle markIdle => OnNode(markIdle.Metadata["$correlationId"], nameof(MarkNodeIdle), n => n.MarkIdle(markIdle, _options.UtcNow())),
            MarkNodeActive markActive => OnNode(markActive.Metadata["$correlationId"], nameof(MarkNodeActive), n => n.MarkActive(markActive, _options.UtcNow())),
            OnboardNode onboard => Handle(onboard),
            ClaimOnboarding claim => OnNode(claim.Metadata["$correlationId"], nameof(ClaimOnboarding), n => n.ClaimOnboarding(claim, _options.UtcNow())),
            OpenNode open => OnNode(open.Metadata["$correlationId"], nameof(OpenNode), n => n.OpenToMarket(open, _options.UtcNow())),
            CloseNode close => OnNode(close.Metadata["$correlationId"], nameof(CloseNode), n => n.CloseToMarket(close, _options.UtcNow())),
            RetireNode retire => OnNode(retire.Metadata["$correlationId"], nameof(RetireNode), n => n.Retire(retire, _options.UtcNow())),
            SetNodeSetting setting => OnNode(setting.Metadata["$correlationId"], nameof(SetNodeSetting), n => n.SetSetting(setting, _options.UtcNow())),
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

    /// <summary>A decision of the market's process manager on an order. An order the store does not hold (deleted since): nothing.</summary>
    private IAggregate OnOrder(string orderId, string command, Action<Ordering> decide)
    {
        if (TryGet<Ordering>(orderId) is not { } aggregate)
        {
            _logger.LogInformation("{Command} for an unknown order — ignored", command);
            return NoOp();
        }
        decide(aggregate);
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

    private IAggregate Handle(OnboardNode command)
    {
        var id = command.Metadata["$correlationId"];
        var aggregate = TryGet<Hosting>(id) ?? Hosting.Create();
        aggregate.StartOnboarding(command, id, _options.UtcNow());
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

    /// <summary>A decision of the market's process manager on a node. A node the store does not hold: nothing.</summary>
    private IAggregate OnNode(string nodeId, string command, Action<Hosting> decide)
    {
        if (TryGet<Hosting>(nodeId) is not { } aggregate)
        {
            _logger.LogInformation("{Command} for an unknown node — ignored", command);
            return NoOp();
        }
        decide(aggregate);
        return aggregate;
    }

    /// <summary>
    /// Each fact is recorded on its own order's stream, saved here, one by one: a redelivery after a crash between two saves records
    /// only the facts that were not (each is once per fact id). A fact names its order by data.order, data.job or correlationid,
    /// and gets the node's name as its data.peer when it gives none; it is recorded only on an order placed on this node. The edge
    /// opened the node's door with its key; a fact it took while its index still showed a key just revoked is still that node's
    /// word on its own order, and is recorded: the node never sends a fact the platform took again, so refusing it here would
    /// leave the order running for ever. A fact naming the platform as its source records nothing.
    /// </summary>
    private IAggregate Handle(ReportFacts command)
    {
        var nodeId = command.Metadata["$correlationId"];
        var now = _options.UtcNow();
        foreach (var fact in (command.Facts ?? []).OfType<JsonObject>())
        {
            var type = Facts.Text(fact, "type");
            var factId = Facts.Text(fact, "id");
            var source = Facts.Text(fact, "source");
            if (type is null || factId is null || source is null || source.StartsWith("io.windlet", StringComparison.OrdinalIgnoreCase)) continue;
            var data = fact["data"] as JsonObject;
            var orderId = (data is null ? null : Facts.Text(data, "order") ?? Facts.Text(data, "job")) ?? Facts.Text(fact, "correlationid");
            if (orderId is null || TryGet<Ordering>(orderId) is not { } ordering) continue;
            var told = (JsonObject)fact.DeepClone();
            if (told["data"] is JsonObject d && d["peer"] is null) d["peer"] = command.Node;
            ordering.RecordFact(nodeId, factId, type, told.ToJsonString(), command.Metadata, now);
            if (ordering.UncommitedEvents().FirstOrDefault() is not { } recorded) continue;
            _domainRepository.Save(ordering);
            _logger.LogInformation("Handled '{Type}' AggregateId:'{Id}' [0]Resulted event:'{Event}' ({Fact})", command.Metadata["command-type"], orderId, recorded.GetType().Name, type);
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
