# Windlet.Market: the rules every change is held to

Windlet.Market is the orders and the nodes: a component that consumes commands from its queue, appends events, and runs
the market's clock (placement, node liveness, deadlines). How a change gets from a requirement to production, for the
Windlet repositories together, is the workspace's lifecycle,
[`Windlet.Api/SDLC.md`](https://github.com/Amarcode-Studios/Windlet.Api/blob/main/SDLC.md); these are the rules of this
repository's own that it holds every change to, and what its reviewer reads with it.

## Design rules

- A command exists only when it has a schema (`src/Adapter/Schemas/<command>/1.0/schema.json`, with `x-source: market`,
  `x-scope`, and `x-sender: person` where only the signed-in person sends it), a mapper, a handler in the Worker, a
  payload sample and a test. The edge validates and gates its own catalogue before the command is queued, and writes
  what it alone knows after validation (an order's floors and price from its menu, who sent it, a node key's hash); the
  Worker validates against this catalogue before it maps.
- Every guard in an aggregate is a silent no-op: the edge refuses in words first, and what reaches the stream that
  cannot apply (a redelivery, a late fact, a fact about another node's order) is not domain history. A command's `time`
  is its `$applies`, the only clock a change is judged against, with the platform's clock as the fallback.
- Facts are events: an order's on its own stream (`Ordering`, keyed by the order's id, its metadata naming the ordering
  account), a node's on its own (`Hosting`, keyed by the account and the name). An event's constructor mirrors its
  properties name for name, because the store rebuilds it through the constructor, and an event that exists on a stream
  is never changed, only versioned.
- Nothing is simulated. The clock places only on nodes that are up and hold a key, on a device that meets the order's
  floors and is free; an order no node takes waits for its deadline (or the queue bound) and fails with its reason.
  Every decision of the clock is an event, written through the aggregates; its view is folded from the store and holds
  nothing the store does not, except when a node was last heard.
- A node's reports are not each a fact: readings are recorded when what placement reads changes, and otherwise at most
  once a bound.
- The clock is one process: one replica runs the host, and the consumer and the clock share one lock.
- Credentials are hashed at rest and never on a stream in clear. No secret in any file of the repository: the host
  reads the environment, and `appsettings.Development.json` holds only local placeholders.
- A message is dead-lettered only when the message is at fault (a schema refusal, an unknown command); a host that cannot
  run its own code, or whose store does not answer (`StoreUnavailableException`, mapped from KurrentDB by `StoreFaults`),
  stops and leaves the message queued (`HostFault`), handling no prefetched message after it; the clock stops the host
  too, so the restarted host rebuilds its view from the store.

## Build

- Domain (the event, the command, the aggregate) → Adapter (the schema, the mapper, the Worker's handler, the clock and
  its view) → Tests (the behaviour through the Worker and the clock with the in-memory repository, assertions on the
  events) → README.
- A behavioural change is proven through the Worker and the clock: every test drives a CloudEvent sample through the
  catalogue, the mapper and the aggregate, and reads the events the repository stored. A change to the consumer, the
  store's client or an event the Synchroniser folds is proven on the workspace testbed too (`Windlet.Api/TESTBED.md`).
- A failing count is never reported as passing.
