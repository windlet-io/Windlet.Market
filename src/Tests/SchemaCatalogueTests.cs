using System.Text.Json;
using System.Text.Json.Nodes;
using Adapter;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// The command catalogue (Adapter/Schemas): one schema per command the Worker maps, in the shape of Windlet.Api's, that
/// every payload sample satisfies and that the Worker refuses a payload by name against.
/// </summary>
public class SchemaCatalogueTests
{
    private static readonly string[] Scopes = ["platform", "tenant", "admin", "tenant-or-admin", "node"];
    private static readonly string SchemasRoot = Path.Combine(AppContext.BaseDirectory, "Schemas");
    private static readonly string SamplesRoot = Path.Combine(AppContext.BaseDirectory, "PayloadSamples");

    private static IEnumerable<string> SchemaFiles => Directory.EnumerateFiles(SchemasRoot, "schema.json", SearchOption.AllDirectories);
    private static string SchemaIdOf(string file) =>
        $"{Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(file)!)!)}/{Path.GetFileName(Path.GetDirectoryName(file)!)}";

    private static IEnumerable<string> MapperSchemaIds =>
        typeof(Worker).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.Namespace == "Adapter.Mappers")
            .Select(t => t.GetProperty("Schema")!.GetValue(Activator.CreateInstance(t))!.ToString()!);

    [Test]
    public void Every_mapper_has_a_schema_and_every_schema_a_mapper()
    {
        var schemas = SchemaFiles.Select(SchemaIdOf).Order().ToList();
        var mappers = MapperSchemaIds.Order().ToList();
        Assert.That(schemas, Is.EqualTo(mappers), "a command exists only when it has a schema, and a schema only for a command the Worker handles");
        Assert.That(schemas, Has.Count.EqualTo(27));
        Assert.That(SchemaCatalogue.FromDirectory().Ids.Order(), Is.EqualTo(schemas));
    }

    [Test]
    public void Every_schema_is_in_the_shape_of_the_api_catalogue()
    {
        foreach (var file in SchemaFiles)
        {
            var schema = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            var id = SchemaIdOf(file);
            Assert.Multiple(() =>
            {
                Assert.That(schema["$schema"]?.GetValue<string>(), Is.EqualTo("https://json-schema.org/draft/2020-12/schema"), id);
                Assert.That(schema["title"]?.GetValue<string>(), Is.Not.Empty, $"{id}: a title, the command's type");
                Assert.That(schema["description"]?.GetValue<string>(), Does.Contain("Produces:"), $"{id}: a description an agent can act on, naming the events");
                Assert.That(schema["type"]?.GetValue<string>(), Is.EqualTo("object"), id);
                Assert.That(schema["additionalProperties"]?.GetValue<bool>(), Is.False, $"{id}: nothing unnamed goes through");
                Assert.That(schema["required"]?.AsArray(), Is.Not.Empty, id);
                Assert.That(schema["x-source"]?.GetValue<string>(), Is.EqualTo("market"), id);
                Assert.That(Scopes, Does.Contain(schema["x-scope"]?.GetValue<string>()), $"{id}: x-scope is the gate");
                if (schema["x-sender"] is { } sender)
                    Assert.That(sender.GetValue<string>(), Is.EqualTo("person"), $"{id}: only the signed-in person, when x-sender is given");
            });
            var mapperType = typeof(Worker).Assembly.GetTypes().Single(t => t.Namespace == "Adapter.Mappers" && t.Name == schema["title"]!.GetValue<string>() + "Mapper");
            Assert.That(mapperType.GetProperty("Schema")!.GetValue(Activator.CreateInstance(mapperType))!.ToString(), Is.EqualTo(id), "the title is the command the mapper maps");
        }
    }

    [Test]
    public void The_persons_acts_are_the_persons_the_accounts_the_accounts_the_nodes_the_nodes_and_the_process_managers_the_platforms()
    {
        var bySender = SchemaFiles.ToDictionary(SchemaIdOf, f => JsonNode.Parse(File.ReadAllText(f))!["x-sender"]?.GetValue<string>());
        var byScope = SchemaFiles.ToDictionary(SchemaIdOf, f => JsonNode.Parse(File.ReadAllText(f))!["x-scope"]!.GetValue<string>());
        Assert.Multiple(() =>
        {
            foreach (var person in new[] { "register-node/1.0", "revoke-node-key/1.0" })
                Assert.That((byScope[person], bySender[person]), Is.EqualTo(("tenant", (string?)"person")), person);
            foreach (var account in new[] { "run-job/1.0", "stop-job/1.0" })
                Assert.That((byScope[account], bySender[account]), Is.EqualTo(("tenant", (string?)null)), account);
            foreach (var platform in new[] { "place-job/1.0", "fail-job/1.0", "stop-overdue-job/1.0", "end-unconfirmed-stop/1.0", "mark-node-up/1.0", "mark-node-lost/1.0", "mark-node-idle/1.0", "mark-node-active/1.0", "claim-onboarding/1.0" })
                Assert.That((byScope[platform], bySender[platform]), Is.EqualTo(("platform", (string?)null)), platform);
            foreach (var admin in new[] { "onboard-node/1.0", "open-node/1.0", "close-node/1.0", "retire-node/1.0" })
                Assert.That((byScope[admin], bySender[admin]), Is.EqualTo(("tenant-or-admin", (string?)null)), admin);
            foreach (var node in new[] { "report-facts/1.0" })
                Assert.That((byScope[node], bySender[node]), Is.EqualTo(("node", (string?)null)), node);
        });
    }

    [Test]
    public void Every_payload_sample_is_what_its_schema_allows()
    {
        var catalogue = SchemaCatalogue.FromDirectory();
        var samples = Directory.EnumerateFiles(SamplesRoot, "*.json").ToList();
        Assert.That(samples, Has.Count.EqualTo(27));
        Assert.Multiple(() =>
        {
            foreach (var sample in samples)
            {
                var envelope = JsonNode.Parse(File.ReadAllText(sample))!.AsObject();
                var schema = envelope["dataSchema"]!.GetValue<string>();
                Assert.That(catalogue.Has(schema), Is.True, $"{Path.GetFileName(sample)}: {schema} is not in the catalogue");
                var data = envelope["data"]!.AsObject();
                data.Remove(Sender.IdField);
                data.Remove(Sender.KindField);
                Assert.That(catalogue.Validate(schema, data.ToJsonString()), Is.Null, $"{Path.GetFileName(sample)}, its sender lifted as the Worker lifts it");
            }
        });
    }

    [Test]
    public void A_payload_the_schema_refuses_is_refused_by_name_and_nothing_is_stored()
    {
        var repo = new InMemoryDomainRepository();
        var sut = new Worker(repo, new WorkerOptions(), NullLogger.Instance, SchemaCatalogue.FromDirectory());

        var noFloor = Helpers.BuildCloudRequest("./PayloadSamples/run-job.json", new Dictionary<string, dynamic?> { ["MemoryBytes"] = null }, DateTime.UtcNow);
        var refusal = Assert.Throws<ArgumentException>(() => sut.Process(noFloor));
        Assert.That(refusal!.Message, Does.Contain("run-job/1.0").And.Contain("MemoryBytes"));

        var unnamed = Helpers.BuildCloudRequest("./PayloadSamples/register-node.json", new Dictionary<string, dynamic?> { ["Key"] = "the key itself" }, DateTime.UtcNow);
        Assert.That(Assert.Throws<ArgumentException>(() => sut.Process(unnamed))!.Message, Does.Contain("Key"), "nothing unnamed goes through");

        var notJson = Helpers.BuildCloudRequest("./PayloadSamples/stop-job.json");
        notJson.Data = "{not json";
        Assert.That(Assert.Throws<ArgumentException>(() => sut.Process(notJson))!.Message, Does.Contain("not JSON"));

        Assert.That(repo.EventStore, Is.Empty);

        // The same payloads, whole, go through: the refusal was the payload's, not the catalogue's.
        sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/run-job.json"));
        Assert.That(repo.EventStore, Has.Count.EqualTo(1));
    }

    [Test]
    public void What_the_aggregates_would_drop_silently_the_schema_refuses_first_by_name()
    {
        var catalogue = SchemaCatalogue.FromDirectory();
        var refused = new (string sample, string field, dynamic? value)[]
        {
            ("run-job", "TenantId", "  "), ("run-job", "Image", "   "), ("run-job", "Asked", "GPU 24"), ("run-job", "Asked", "gpu\n"),
            ("run-job", "DeadlineSeconds", 0), ("run-job", "MemoryBytes", -1), ("run-job", "PricePerSecond", -0.1), ("run-job", "Currency", "eur"),
            ("run-job", "CorrelationId", "not-a-uuid"), ("register-node", "Name", "Lab A"), ("register-node", "KeyHash", "abc"),
            ("register-node", "TenantId", " "), ("revoke-node-key", "Node", "lab_a"), ("mark-node-idle", "Since", "yesterday"), ("mark-node-idle", "Since", null), ("mark-node-active", "Node", "Lab A"), ("stop-job", "TenantId", " "),
            ("land-job-result", "Name", "clip.mp4\n"), ("land-job-result", "Sha256", new string('a', 64) + "\n"), ("land-job-result", "Store", "s3:https://"), ("land-job-result", "Store", "azure-blob:https://key:secret@acct.blob.core.windows.net/runs"), ("store-job-output", "Store", "s3:https://"), ("store-job-output", "Store", "s3:https://user@s3.example/b?region=x"), ("land-job-result", "Store", "s3:https://s3.example:99999/b"), ("land-job-result", "Store", "s3:https://a..b/x"), ("land-job-result", "Store", "s3:https://./b"), ("store-job-output", "Store", "s3:https://.example/b"),
        };
        Assert.Multiple(() =>
        {
            foreach (var (sample, field, value) in refused)
            {
                var request = Helpers.BuildCloudRequest($"./PayloadSamples/{sample}.json", new Dictionary<string, dynamic?> { [field] = value }, DateTime.UtcNow);
                Sender.Lift(request);
                var refusal = catalogue.Validate(request.DataSchema.ToString(), request.Data.ToString()!);
                Assert.That(refusal, Is.Not.Null.And.Contain(field), $"{sample}: {field} = '{value}'");
            }
        });
    }

    [Test]
    public void An_output_tar_says_where_every_file_begins_and_no_other_archive_says_it_of_any()
    {
        var catalogue = SchemaCatalogue.FromDirectory();
        string? Check(string? archive, long? offset)
        {
            var data = JsonNode.Parse(File.ReadAllText(Path.Combine(SamplesRoot, "store-job-output.json")))!["data"]!.AsObject();
            if (archive != null) data["Archive"] = archive;
            if (offset != null)
                foreach (var file in data["Files"]!.AsArray())
                    file!["Offset"] = offset;
            return catalogue.Validate("store-job-output/1.0", data.ToJsonString());
        }
        Assert.Multiple(() =>
        {
            Assert.That(Check("output.tar", 512), Is.Null);
            Assert.That(Check("output.tar.gz", null), Is.Null);
            Assert.That(Check(null, null), Is.Null);
            Assert.That(Check("output.tar", null), Does.Contain("Offset"), "an output.tar with a file that does not say where it begins");
            Assert.That(Check("output.tar", -1), Does.Contain("Offset"));
            Assert.That(Check("output.tar.gz", 512), Does.Contain("Offset"), "an offset into a gzip stream");
            Assert.That(Check(null, 512), Does.Contain("Offset"), "an offset the unnamed archive would drop");
            Assert.That(Check("output.zip", 512), Does.Contain("Archive"));
        });
    }

    [Test]
    public void A_message_without_a_schema_or_a_source_is_refused_by_name()
    {
        var sut = new Worker(new InMemoryDomainRepository(), new WorkerOptions(), NullLogger.Instance, SchemaCatalogue.FromDirectory());
        var noSchema = Helpers.BuildCloudRequest("./PayloadSamples/run-job.json");
        noSchema.DataSchema = null!;
        Assert.That(Assert.Throws<ArgumentException>(() => sut.Process(noSchema))!.Message, Does.Contain("DataSchema"));
        var noSource = Helpers.BuildCloudRequest("./PayloadSamples/run-job.json");
        noSource.Source = null!;
        Assert.That(Assert.Throws<ArgumentException>(() => sut.Process(noSource))!.Message, Does.Contain("Source"));
    }

    [Test]
    public void A_schema_the_catalogue_does_not_hold_is_the_mappers_refusal_not_the_catalogues()
    {
        var catalogue = SchemaCatalogue.FromDirectory();
        Assert.That(catalogue.Validate("onboard-individual/1.0", JsonSerializer.Serialize(new { UserId = "x" })), Is.Null, "an unknown schema validates nothing");
        var sut = new Worker(new InMemoryDomainRepository(), new WorkerOptions(), NullLogger.Instance, catalogue);
        var accounts = Helpers.BuildCloudRequest("./PayloadSamples/stop-job.json");
        accounts.DataSchema = new Uri("onboard-individual/1.0", UriKind.RelativeOrAbsolute);
        Assert.That(Assert.Throws<Exception>(() => sut.Process(accounts))!.Message, Does.Contain("can't find a mapper"), "an account's command is Accounting's");
    }

    [Test]
    public void A_resolved_inputs_key_is_at_most_256_bytes()
    {
        var catalogue = SchemaCatalogue.FromDirectory();
        string Payload(int length) => "{\"CorrelationId\":\"5b0c6a7e-1d2f-4e3a-9b8c-7d6e5f4a3b2c\",\"TenantId\":\"a\",\"Asked\":\"s\",\"Accepted\":[{\"Offer\":\"s\",\"PricePerSecond\":0,\"Model\":\"m\",\"DeviceNames\":[\"d\"]}],\"Image\":\"i\",\"MemoryBytes\":1,\"ComputeApi\":\"cuda\",\"PricePerSecond\":1,\"Currency\":\"EUR\",\"ResolvedInputs\":[{\"Key\":\"" + new string('a', length) + "\",\"Bytes\":1}]}";
        Assert.That(catalogue.Validate("run-job/1.0", Payload(256)), Is.Null);
        Assert.That(catalogue.Validate("run-job/1.0", Payload(257)), Is.Not.Null);
    }
}
