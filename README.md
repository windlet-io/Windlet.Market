# Windlet.Market

The market of **Windlet**: the orders an account places on its own cards and the nodes that run them. A component that consumes
commands from its queue (`sbq-windlet-market`) and appends events to KurrentDB under the category `WindletMarket`. It keeps
no clock: what is due on one (a placement, a node silent too long, a deadline, a grace) is a command of the market's process
manager, market-pm in Windlet.ProcessManagers. Windlet.Synchroniser folds the events into the index Windlet.Api reads;
nothing of an order or a node is held by the API. A node's readings are telemetry, never an event here: Windlet.Api hands
them to Windlet.Telemetry.

## Commands

| Command | Sent by | Produces |
| --- | --- | --- |
| `run-job` | the account (person or agent); the edge writes the order's floors (its host memory one when it has one), what it accepts and the sender | `JobQueuedV9` (Windlet.Ui#141; its inputs as `InputsResolvedV1`, or `InputsResolvedV2` with each input's own store when any is read from the account's own store, Windlet.Ui#288; its account's own card since Windlet.Ui#171): `Asked`, the offer's id, and `Accepted`, the offers it accepts each with its price per second as the edge wrote it, its disk included, its `Model` and the `DeviceNames` its cards are matched by, with its `DiskBytes`, `ImageBytes` (the image's size from the platform's registry, Windlet.Ui#62), `Network` and `Sites`, `Port` and `Endpoint` and `Land` (Windlet.Ui#108) when it has them, `InputsResolvedV1` holding the objects its `Inputs` expand to (key and bytes), and `OrderNamedV1` with its `Name`, what it is for in its sender's words, when it has one (Windlet.Ui#281; a blank one records none); it is billed at the highest accepted price until its placement sets one (Windlet.Ui#142). An order by size and a node's floors are retired (Windlet.Ui#234): the schema refuses `Size`, `ImageRoomFloorBytes` and `DownloadFloorBytesPerSecond`, and the versions they were recorded on (`JobQueuedV1` to `V8`, `V10`, `V11`) stay readable; an order of an account whose store is on one of its nodes' own disks (`storage.own_store` `local:<node>:/<path>`, Windlet.Ui#288) carries `Node` and `Store`, and is then held to that node, `JobHeldToNodeV1` after the order: placed on no other node, and failed at once when that node fails it before its job starts, since no other node could run it; an input kept on a node's own disk is taken only for an order held to that node |
| `stop-job` | the account | `JobStoppedV1` (not placed yet) or `JobStoppingV1` (placed: its node is asked) |
| `register-node` | the person, signed in; the edge mints the node's key and sends its hash | `NodeRegisteredV1`, or `NodeKeyReplacedV1` for a name registered again |
| `revoke-node-key` | the person, signed in | `NodeKeyRevokedV1` |
| `report-facts` | the node, with its key (`InputsFetched` only while the order is placed and not started) | `NodeFactReportedV1` on each order's stream; `JobListening`, once, after `JobStarted` on an order with a port, is `JobListeningV1` instead (what `get-orders` and the stream's `JobListening` tell the renter the job's endpoint from); a `JobFailed` before `JobStarted` for one of the node's own reasons is `JobRequeuedV1` instead (below) |
| `store-job-output` | the platform credential, through the API, once it has completed the node's upload | `OutputsStoredV1` (the first 100 files) and an `OutputListedV1` for each further 100; with `Archive`, the archive's name, `OutputsStoredV2` and `OutputListedV2`, each file with its `Offset` in an `output.tar` (Windlet.Ui#247); with `Store`, the store the node wrote it to in the account's own storage, its kind first (`s3:https://…`, `azure-blob:https://…` or `local:<node>:/<path>`, the last only for an order held to that node), which needs `Archive` and `Sha256` (the archive's SHA-256, 64 hex), `OutputsStoredV3` and `OutputListedV2` (Windlet.Ui#288); a `Store` without them, of another kind, an `s3:` or `azure-blob:` one not over https, or a `local:` one for an order not held to its node, records nothing |
| `land-job-result` | the platform credential, through the API, once it has completed the node's upload of one file of `/land`, for an order that asked to land its results (Windlet.Ui#108) | `ResultLandedV1`, whatever the order's phase; with `Store`, the account's own store the node wrote the file to, its kind first (`s3:`, `azure-blob:`, or `local:<node>:` only for an order held to that node), `ResultLandedV2` (Windlet.Ui#288); the same name twice appends nothing |
| `fail-job-output` | the platform credential, through the API or market-pm | `OutputFailedV1` with one of three reasons |
| `forget-job-output` | the platform credential, through the API, once the archive is deleted | `OutputForgottenV1` |
| `set-job-output-keep` | the platform credential, through the API, for the account's `set-expiry` (Windlet.Ui#248); `run-job`'s `KeepDays` sets it with the order | `OutputKeepSetV1` (Days from the store, 0 until deleted, or Until a moment; neither gives it back to the account's), only for an order with a disk whose output has not failed or been forgotten, and only when the value changes |
| `set-job-output-name` | the platform credential, through the API, for the name a person gives one file of an order's output, a trained model's (Windlet.Ui#252) | `OutputFileNamedV1` (the file's `Path` as the output lists it, and its `Name`, bounded to 80 characters; null gives it back its made name), only for a stored output, a relative path and a name that can be kept, at most 1000 files named per order, and only when the name changes |
| `record-order-results` | the platform credential, through the API, for the results a person or their agent set on an ended order, a results.md the edge stored beside its output (Windlet.Ui#271) | `OrderResultsSetV1` (its `Bytes`, at most 256 KiB, counted in the account's storage; 0 clears them), only for the account's own ended order; each set is recorded, and clearing none records nothing |
| `expire-job-output` | the platform credential, through the API, for expiry-pm, once the archive is deleted (Windlet.Ui#248) | `OutputExpiredV1` with the reason, once, for a stored output: it reads forgotten |
| `place-job` | market-pm, on a free device of a node that is up, holds a key and meets the order's floors, with the accepted `Offer` the device's name matched, and never as one it does not accept | `JobPlacedV3` (Windlet.Ui#142: the `Offer`, its `Model` and the `PricePerSecond` it was accepted at, which the order is billed at from its placement; a requeued order's next placement records its own). An order by size, taken before Windlet.Ui#234, accepts no offer and is placed no more; `JobPlacedV1` and `V2` stay readable; an order held to a node (`JobHeldToNodeV1`) only on that node of its own account |
| `fail-job` | market-pm: `node-lost` (its node is lost) or `no-node-in-time` (no node took it within the platform's `market.queue_wait_seconds`) or `inputs-not-fetched` (placed, not started, past `storage.input_seconds`) | `JobFailedV1`, or `JobRequeuedV1` for a placed order not started (below) |
| `stop-overdue-job` | market-pm, for a job running past its `DeadlineSeconds` | `JobStoppingV1` |
| `end-unconfirmed-stop` | market-pm, for a stop its node did not confirm within the grace | `JobStoppedV1` |
| `mark-node-up` | market-pm, for a node holding a key whose readings are recent | `NodeStateChangedV1` (up) |
| `mark-node-lost` | market-pm, for a node that is up and silent past the bound | `NodeStateChangedV1` (lost) |
| `mark-node-idle` | market-pm, with `Since`, for a node open to orders (open, or registered on an account), up and holding a key that has had nothing to run since then, for longer than the platform allows (Windlet.Ui#204) | `NodeIdledV1` (`Since`, `IdledAt`), once for each idle stretch |
| `mark-node-active` | market-pm, when an order is placed on a node that was said idle | `NodeIdleEndedV1` (`EndedAt`), only while the node is idle |
| `onboard-node` | an administrator on the fleet's account, or an account's owner, admin or their agent on its own; the edge mints a one-time token, answers it once in the machine's startup script and sends its hash and expiry | `NodeOnboardingStartedV1`, again only while the node is onboarding (the new token replaces the old) |
| `claim-onboarding` | the edge, when the machine brings the token and the hash of the key it made itself | `NodeOnboardedV1`, once, with the node's token before it expires, and `NodeOpenedV1` with it for an account's node (`Opens`) |
| `open-node` | an administrator or the account's owner, admin or their agent, for an onboarded or closed node holding a key | `NodeOpenedV1` |
| `close-node` | an administrator, or an account's owner, admin or their agent, for an open node or one registered on an account | `NodeClosedV1` |
| `set-node-setting` | the node's account, its person or agent; a null `Value` puts the setting back to the machine's own | `NodeSettingSetV1` |
| `retire-node` | an administrator, or an account's owner, admin or their agent | `NodeRetiredV1`: its key opens nothing, and nothing brings it back |

**An order its node fails before it starts** (Windlet.Ui#59). A node's `JobFailed` before `JobStarted` for one of its own reasons
(`Ordering.NodeSideReasons`: it stopped or restarted, its engine, device, disk, room or link let it down, its owner's registry
list, its inputs, or a reason that starts `its inputs were not fetched: ` and is at most 400 characters), or market-pm's `node-lost` or `inputs-not-fetched` for such an order, is the node's failure and not the
order's: the order is `JobRequeuedV1`, queued again as its next attempt (2, then 3) with the node and the reason, and is never
placed on that node again; that node's later facts count for nothing. Its client's stop, a start already told, or a reason that is
the order's (its image not found, its container failed or ran out of memory) end it as before. A third such failure ends it with
`JobFailedV1`, the node's reason followed by "it was placed on 3 nodes and none could run it, so nothing was billed: order it
again later"; a requeued order no node takes within `market.queue_wait_seconds` of its requeue ends with "no other node could take it after its node failed it,
so nothing was billed: order it again later". When the last node's reason was no room for its image or an image past its bound,
either ending names get-menu's `image_most_bytes` and says to order one that fits, in place of ordering it again later.

**A node is said idle once for each idle stretch** (Windlet.Ui#204). `mark-node-idle` records `NodeIdledV1` only for a node that holds a key, is up and takes orders (open, or registered on an account and neither closed nor retired), with a `Since` no later than the command's time; while the stretch lasts, the command again, redelivered or with a later `Since`, records nothing. Once a stretch has ended, only a `Since` later than the last one told starts the next: its own command redelivered, or an older one, records nothing. The stretch ends with `NodeIdleEndedV1` when market-pm says an order was placed on the node (`mark-node-active`), and with no event of its own when the node is closed (`NodeClosedV1`), retired (`NodeRetiredV1`) or lost (`NodeStateChangedV1`, lost): those facts already say it, so a reader of the stream ends the stretch on them. After any of these the next `mark-node-idle`, once the node is open and up again, is a new stretch and is recorded. How long a node may wait is market-pm's bound, never the market's.

**Every end is metered** (Windlet.Ui#94, decision 16). In the same append as an order's end, whatever ended it, `RunMeteredV1` records the whole seconds it ran from its node's `JobStarted` to its end on the platform's clock, the seconds billed, its `Cause` (`job`, `client` or `node`), its receipt's price and the amount billed in whole millionths of its currency, rounded once. An order ends once, so it is metered once; one that never started ran 0 seconds. **A job its node ends after its start bills nothing** (decision 14): market-pm's `node-lost`, a node's `JobFailed` for one of `NodeSideReasons`, or a `JobStopped` nobody asked for are `Cause: node`, with `BilledSeconds` 0; a `JobStopped` nobody asked for before the start is the job's. A stop its node never confirmed (`end-unconfirmed-stop`) is billed up to when it was asked, never through the node's grace (decision 19). The end's own reason is kept as it is, since readers know a lost order by it. **An order placed on a node of its own account's costs nothing** (Windlet.Ui#173), however it was ordered: its `RunMeteredV1` carries price and amount 0 and its seconds. The decision is the end's, recorded on that fact, so an order placed on its own node and given back is billed by the node that runs it at last. Its placement still records the offer's price, which readers show as 0 for an own node (Windlet.Api's `Views.ChargedPerSecond`). The renter's bill and a host's earning read this one fact.

The process manager's commands are platform-scope (`x-scope: platform`): only the platform credential sends them, through
Windlet.Api. Each carries what the decision needs and the market guards it on its own stream: an order placed once, failed
for a reason that fits it (node-lost only once placed, no-node-in-time only before), asked to stop once, ended by the market
only after it was asked; a node brought up only while it holds a key, lost only while up, said idle once for each idle stretch. The node commands are
`tenant-or-admin`: an onboarded node goes onboarding, onboarded, open, closed (and open again), retired: an account's node opens with its claim, the fleet's when an administrator sends `open-node`; it is keyed only by the
claim of its onboarding, never by a registration. A node registered on an account has no such status until it is closed or
retired, and is placed on while it holds a key. The reasons the events record are the
market's (`Ordering`). `NodeReadingsReportedV1`, recorded before the readings left the stream, still replays and is never
raised again.

## Streams

`WindletMarket-Ordering-<order id>` (the metadata's `tenant-id` is the ordering account) and
`WindletMarket-Hosting-<node id>`, the node id derived from the account and the node's name. The category starts with
`Windlet`, the prefix the Synchroniser reads.

## Settings

From the environment, `appsettings.json` for the defaults and `appsettings.Development.json` for the local placeholders:
`EVENTSTORE_LINK`, `EVENTSTORE_CERTIFICATE`, `EVENTSTORE_CERTIFICATEPRIVATEKEY`, `BUS_LINK`, `QUEUE_NAME`,
`EVENT_CATEGORY`. The bounds (a node's silence, a stop's grace, an order's wait) are market-pm's settings.

## Build and run

```bash
bash scripts/gate.sh
dotnet run --project src/Host
```

The local gate builds and tests the solution in Release and ends in `GATE GREEN`. Run on this machine, the host uses the
testbed's KurrentDB and RabbitMQ (`appsettings.Development.json`).

An output is expected exactly when an order taken with a disk (`JobQueuedV3`, `JobQueuedV6`, `JobQueuedV7`, `JobQueuedV8`, or `JobQueuedV4`, `JobQueuedV9`, `JobQueuedV10` or `JobQueuedV11` with one) told `JobStarted` and then ended `JobFinished`, `JobStopped` (the node's, or the market's own stop of an unconfirmed one) or the node's `JobFailed` saying `output_follows`: it is pending from that end until `store-job-output` or `fail-job-output`, each accepted once; `forget-job-output` (`OutputForgottenV1`) or `expire-job-output` (`OutputExpiredV1`, the platform's once it was kept as long as it was to be, Windlet.Ui#248) only for a stored one, which then reads forgotten. `run-job`'s `KeepDays` on an order with a disk, and `set-job-output-keep` after, record its own value as `OutputKeepSetV1`. An order ended `JobFailed` without saying so, stopped before its start, or taken before disks, has none; `FilesTruncated` on `OutputsStoredV1`, `OutputsStoredV2` and `OutputsStoredV3` is the node's own flag for its listing, and on `OutputsStoredV3` so are `Bytes` and `Sha256`: the platform cannot read the account's own store.
