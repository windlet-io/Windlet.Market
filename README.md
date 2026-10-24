# Windlet.Market

The market of **Windlet**: the orders an account places by size and the nodes that run them. A component that consumes
commands from its queue (`sbq-windlet-market`), appends events to KurrentDB under the category `WindletMarket`, and runs
the market's clock. Windlet.Synchroniser folds the events into the index Windlet.Api reads; nothing of an order or a node
is held by the API.

## Commands

| Command | Sent by | Produces |
| --- | --- | --- |
| `run-job` | the account (person or agent); the edge writes the size's floors and price from its menu, and the sender | `JobQueuedV1` |
| `stop-job` | the account | `JobStoppedV1` (not placed yet) or `JobStoppingV1` (placed: its node is asked) |
| `register-node` | the person, signed in; the edge mints the node's key and sends its hash | `NodeRegisteredV1`, or `NodeKeyReplacedV1` for a name registered again |
| `revoke-node-key` | the person, signed in | `NodeKeyRevokedV1` |
| `report-readings` | the node, with its key | `NodeStateChangedV1` (up), `NodeReadingsReportedV1` |
| `report-facts` | the node, with its key | `NodeFactReportedV1` on each order's stream |

## The clock

One process, ticking every `TICK_MILLISECONDS`:

- a node silent past `NODE_SILENCE_SECONDS` is lost (`NodeStateChangedV1`), and the orders it ran fail (`JobFailedV1`,
  "the node that ran it was lost");
- a queued order is placed (`JobPlacedV1`) on a free device of a node that is up and holds a key, whose memory and
  compute meet the order's floors; with none, it waits for its `DeadlineSeconds` (or `QUEUE_WAIT_SECONDS` when it names
  none) and fails ("no node could take it before its deadline"). Nothing is simulated;
- a job running past its `DeadlineSeconds` is asked to stop (`JobStoppingV1`); a stop its node does not confirm within
  `STOP_GRACE_SECONDS` is ended by the market (`JobStoppedV1`).

The clock reads a view folded from the market's own events: rebuilt from the store when the host starts, kept current
by the repository after every save. When a node was last heard is the process's own; after a restart every node counts
as heard at the start. The deployment runs one replica.

## Streams

`WindletMarket-Ordering-<order id>` (the metadata's `tenant-id` is the ordering account) and
`WindletMarket-Hosting-<node id>`, the node id derived from the account and the node's name. The category starts with
`Windlet`, the prefix the Synchroniser reads.

## Settings

From the environment, `appsettings.json` for the defaults and `appsettings.Development.json` for the local placeholders:
`EVENTSTORE_LINK`, `EVENTSTORE_CERTIFICATE`, `EVENTSTORE_CERTIFICATEPRIVATEKEY`, `BUS_LINK`, `QUEUE_NAME`,
`EVENT_CATEGORY`, `TICK_MILLISECONDS` (1000), `NODE_SILENCE_SECONDS` (90), `STOP_GRACE_SECONDS` (30),
`QUEUE_WAIT_SECONDS` (900), `READINGS_RECORD_SECONDS` (60).

## Build and run

```bash
bash scripts/gate.sh
dotnet run --project src/Host
```

The local gate builds and tests the solution in Release and ends in `GATE GREEN`. Run on this machine, the host uses the
testbed's KurrentDB and RabbitMQ (`appsettings.Development.json`).
