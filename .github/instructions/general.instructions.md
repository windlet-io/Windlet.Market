# Windlet.Market: the rules every change is held to

Windlet.Market is the orders and the nodes: a processing component that consumes commands from its queue and appends
events. It has no clock: placement, node liveness and deadlines are commands of the market's process manager (market-pm,
Windlet.ProcessManagers), and the kinds of component are `Windlet.Api/ARCHITECTURE.md`. How a change gets from a requirement to production, for the
Windlet repositories together, is the workspace's lifecycle,
[`Windlet.Api/SDLC.md`](https://git.dotquant.io/amarcode-studios/Windlet.Api/src/branch/main/SDLC.md); these are the rules of this
repository's own that it holds every change to, and what its reviewer reads with it.

## Design rules

- A command exists only when it has a schema (`src/Adapter/Schemas/<command>/1.0/schema.json`, with `x-source: market`,
  `x-scope`, and `x-sender: person` where only the signed-in person sends it), a mapper, a handler in the Worker, a
  payload sample and a test. The edge validates and gates its own catalogue before the command is queued, and writes
  what it alone knows after validation (an order's floors and the offers it accepts, a node key's hash); the
  Worker validates against this catalogue before it maps.
- Who sent a command is its sender, declared by no schema and recorded in its events' metadata (an order's `JobQueued`
  also keeps it as its own fields, as it did before Windlet.Ui#48): the edge writes `SenderId` and `SenderKind`
  (person, agent, node, admin, system) on every command from the credential, and the Worker lifts them off the payload
  before the schema reads it (`Adapter/Sender.cs`) into the command's metadata, so every event of that command carries
  `sender-id` and `sender-kind` (amarcode-studios/Windlet.Ui#48), and an agent's the key it was sent with, `sender-key` and
  `sender-key-label` (the key's id and label, Windlet.Ui#184); a fact rebuilt for another stream's metadata copies them over.
  A sender the edge never writes (another kind, an id that is no text of 1 to 256 characters, one without the other) is
  refused by the field's name, as a schema refuses.
- Every guard in an aggregate is a silent no-op: the edge refuses in words first, and what reaches the stream that
  cannot apply (a redelivery, a late fact, a fact about another node's order) is not domain history. A command's `time`
  is its `$applies`, the only clock a change is judged against, with the platform's clock as the fallback.
- Facts are events: an order's on its own stream (`Ordering`, keyed by the order's id, its metadata naming the ordering
  account), a node's on its own (`Hosting`, keyed by the account and the name). An event's constructor mirrors its
  properties name for name, because the store rebuilds it through the constructor, and an event that exists on a stream
  is never changed, only versioned.
- No timer, no polling loop, no view: what is due on a clock arrives as a process manager's command, platform-scope
  (`x-scope: platform`), carrying everything the decision needs; the aggregate guards it on its own stream and records the
  market's own reason. Nothing is simulated: an order no node takes fails with its reason when the process manager says
  its wait is over.
- A node's readings are telemetry and never an event: they go from Windlet.Api to Windlet.Telemetry. An aggregate
  exposes its id and its command handlers, nothing else.
- Credentials are hashed at rest and never on a stream in clear. No secret in any file of the repository: the host
  reads the environment, and `appsettings.Development.json` holds only local placeholders.
- A message is dead-lettered only when the message is at fault (a schema refusal, an unknown command); a host that cannot
  run its own code, or whose store does not answer (`StoreUnavailableException`, mapped from KurrentDB by `StoreFaults`),
  stops and leaves the message queued (`HostFault`), handling no prefetched message after it.

## Build

- Domain (the event, the command, the aggregate) → Adapter (the schema, the mapper, the Worker's handler) → Tests (the
  behaviour through the Worker with the in-memory repository, assertions on the events) → README.
- A behavioural change is proven through the Worker: every test drives a CloudEvent sample through the
  catalogue, the mapper and the aggregate, and reads the events the repository stored. A change to the consumer, the
  store's client or an event the Synchroniser folds is proven on the workspace testbed too (`Windlet.Api/TESTBED.md`).
- A failing count is never reported as passing.

## Logs

- Logs leave the host twice: the console stays one readable line for people (`kubectl logs`, the testbed), and `AddShippedLogs` sends the same lines over OTLP to the log store when `OTEL_EXPORTER_OTLP_ENDPOINT` is set (the IaC sets it, with `OTEL_SERVICE_NAME` and `service.namespace=windlet`); unset, nothing ships. The store's format never touches the console. Lines outlive the pod for 90 days: read them with `get-log-summary` and `list-log-lines`.
- `CommandLogScope` (Adapter) holds the message's correlation id and command type for its whole handling, catches included, so one filter follows a command through the API, the queue and this component. It opens on what the envelope says and never throws; a line about an unreadable payload reads `unknown`, as does an id that does not read as one, because a console prints a scope as it is; an envelope that does not parse has no command to name and opens no scope.
