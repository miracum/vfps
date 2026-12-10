# HA chaos testing in CI

`.github/workflows/ha-chaos.yaml` stands vfps up in a highly available configuration - three
replicas spread across three zones, backed by a replicated CloudNativePG cluster - and then breaks
it on purpose while asserting that it keeps its promises. The deployment side of that configuration
is described under
[Running more than one replica](../deployment/production.md#running-more-than-one-replica).

## 1. What this is actually testing

**Availability is not the interesting property.**

A pseudonymization service has a stronger obligation than staying up. It hands a caller a pseudonym
and implicitly promises that the pseudonym is stable and resolvable forever. `Create` is idempotent -
`PseudonymAppService.CreateTrustedAsync` returns the existing set when one exists rather than minting
a new value - and that idempotency is the contract callers build their retries on.

So a failover that loses committed transactions does not show up as errors. It shows up as a
pseudonym the caller already holds that no longer resolves, and a later `Create` for the same
original value quietly returning a _different_ pseudonym - one research subject silently split into
two. Every pod is `Running`, every probe is green, the error rate is zero, and the data is wrong.

The test therefore gates on four properties:

|        | Property                                                                                                                                      | How it is measured                                                                                       | Budget                                                                                                                                  |
| ------ | --------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------- |
| **P1** | **Availability.** Calls succeed within a bounded client retry budget **and a per-call deadline**.                                             | Two durations: the longest run of seconds with no successful call, and total failure-equivalent seconds. | `RESILIENCE_MAX_OUTAGE_SECONDS` (30) and `RESILIENCE_MAX_UNAVAILABLE_SECONDS` - see [§7](#p1-is-gated-on-durations-not-a-failure-rate). |
| **P2** | **Pseudonym stability.** Every `(original → pseudonym)` pair observed before chaos re-`Create`s to the byte-identical pseudonym afterwards.   | Sampled ledger, replayed in a verification pass.                                                         | **Zero.**                                                                                                                               |
| **P3** | **Reverse lookup survives.** `Get(namespace, pseudonym_value)` for that same sample still returns its original value.                         | Same verification pass.                                                                                  | **Zero.**                                                                                                                               |
| **P4** | **Pseudonyms stay unique.** In a namespace short enough to collide constantly, no pseudonym is ever issued or stored for two original values. | Every pair, not a sample: checked live, by P2/P3 replay, and by listing the whole namespace.             | **Zero.**                                                                                                                               |

P2 and P3 are the reason this exists. P4 is the mirror image: two subjects silently merged into one.

### P4: a namespace that collides on purpose

With realistic pseudonym lengths a collision is a once-a-month event, so the main namespace never
exercises the path that handles it. P4 therefore sends a share of the load
(`RESILIENCE_COLLISION_SHARE`, 25%) to a second namespace, created fresh for each run, with 3-character
Base32 pseudonyms: 32,768 possible values. Calls go there until it is 25% full - the threshold at
which the UI starts warning - so about one `Create` in eight has to draw again, and a run collides
roughly 1,200 times, some of them during a failover. Every pair the service returned is kept and then
checked three ways: no pseudonym came back for two original values during load; each one still
re-`Create`s and resolves the same way after the settle period; and a full `List` of the namespace has
no value stored twice. A `FailedPrecondition` (out of attempts to find a free value) counts as a
violation too: at 25% full that should happen about once in a million calls.

The trimmed pull-request run's load window is too short to fill the namespace all the way, which
still leaves several hundred collisions. A longer run can use a longer length -
`RESILIENCE_COLLISION_PSEUDONYM_LENGTH=4` is 1,048,576 values and takes several hours at the default
rate to reach 25%.

### Measurement traps

Three ways a load test can report a healthy service that wasn't, and how this one avoids them.

**The retry policy is deliberately narrow.** `ResilienceTests` retries `Unavailable` only.
`Internal` is how a genuine server-side failure surfaces, so retrying it would hide precisely what is
under test.

**Every call carries a deadline.** vfps answers an 8ms call and a 22-second call with the same
`OK`, so without one, P1 cannot see a stall at all - the first run in CI returned **zero failed
RPCs** while latency climbed past twenty seconds, and the only thing that eventually registered was
the in-flight ceiling saturating. That turns a graded availability measure into a cliff whose height
depends on how the harness was sized rather than on how the service behaved. A deadline is also
simply what a real caller sets: a pseudonymization call that takes twenty seconds has failed,
whatever status eventually comes back. `RESILIENCE_MAX_IN_FLIGHT` must stay well above
`RatePerSecond * CallDeadline`, or the ceiling fires first and the cliff returns; the test says so
explicitly when shedding outweighs real failures.

**The load profile is an open model.** In a closed model, every virtual user waits for its own
response before issuing the next request. When the database fails over and latency spikes, a closed
model simply issues fewer requests, so the outage shows up as a throughput dip rather than as
errors, systematically understating impact.
`OpenModelLoadRunner` dispatches on a wall-clock schedule and never waits, so offered load stays flat
and an outage lands where it belongs - in the failure count. For the same reason, load shedding past
`MaxInFlight` is **counted as a failure** rather than quietly dropped: silently issuing less work
under stress is the closed-model blind spot by another name.

## 2. Cluster topology

kind, one control-plane and three workers, each labelled with a synthetic zone
(`tests/chaos/ha/kind-config.yaml`). A single-node cluster makes most of this untestable:
`topologySpreadConstraints` becomes a no-op, CNPG's three instances all land on the same kubelet, and
there is nothing to drain.

The load generator is pinned to the **control-plane** node, which the drain scenario never targets.
Its ledger of issued pseudonyms lives in that one pod's memory for the whole run, so an eviction
would not merely interrupt the load - it would destroy the only record of what the service promised,
taking P2 and P3 with it.

## 3. Database: CloudNativePG

`tests/chaos/ha/cnpg-cluster.yaml`: three instances, `primaryUpdateStrategy: unsupervised`, required
pod anti-affinity by hostname, and `max_connections: 200` budgeted against the
`Maximum Pool Size=25` per replica that `vfps-ha-values.yaml` sets.

### Synchronous replication is not optional here

```yaml
postgresql:
  synchronous:
    method: any
    number: 1
    dataDurability: required
```

With CNPG's default asynchronous streaming replication, a promoted standby may be behind the
primary's last acknowledged commit. A pseudonym vfps already returned to a caller can therefore be
gone after failover - which is exactly the P2/P3 violation above. Left async, the test would be both
flaky _and_ right to fail: a real defect indistinguishable from noise.

Requiring one standby to acknowledge every commit means promotion cannot lose an acknowledged write.
That is what makes P2 and P3 legitimately zero-tolerance.

!!! warning "Never take down more than one database instance at a time"

    With three instances and `number: 1`, losing the primary leaves two and writes continue; losing
    a primary _and_ a standby leaves one, quorum is unreachable, and writes block indefinitely. That
    is correct PostgreSQL behaviour, not a vfps bug. `run.sh` therefore sequences primary kills by
    cluster health rather than by a timer, and never runs two database scenarios concurrently.

### Chart wiring

`postgres.enabled: false` plus CNPG's generated `vfps-db-app` secret, which `helm template` renders
as:

```text
ConnectionStrings__PostgreSQL: "Host=vfps-db-rw:5432;Database=vfps;…;Maximum Pool Size=25;Gss Encryption Mode=Disable;"
PGPASSWORD: secretKeyRef{ name: "vfps-db-app", key: "password" }
```

Two details that make it work:

- `database.username` must match `bootstrap.initdb.owner`. The chart reads the username from values
  rather than from the secret, so a mismatch fails at connect time, not at render time.
- Point at the **`-rw`** Service. CNPG repoints it at the new primary on promotion; `-ro` and `-r`
  would silently send writes to a standby.

Migrations need no superuser - there is no `CREATE EXTENSION` anywhere in `src/Vfps/Migrations/` - so
CNPG's non-superuser app owner is sufficient.

## 4. Install to steady state before any chaos

Non-negotiable, and the most likely source of a confusing red build. The migrations Job plus the
`wait-for-migrations-job` init container mean a database disruption _during_ install fails
`helm upgrade --wait` outright, and `migrationsJob.backoffLimit: 3` gives only so much cover.
`run.sh` waits for three ready CNPG instances and a completed rollout before applying the first
chaos object.

## 5. Scenarios

Run sequentially under continuous load. Durations are `DURATION_*` variables in `run.sh`; the load
window is computed as their sum plus `LOAD_MARGIN_SECONDS`, so the two halves can never disagree
about how long the run is.

| #   | Scenario               | Mechanism                                                                                | What it proves                                                                                                                                                                 |
| --- | ---------------------- | ---------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| 0   | `baseline`             | nothing injected                                                                         | The ambient error floor. Without it you cannot tell a chaos-induced failure from a flaky runner.                                                                               |
| 1   | `vfps-pod-kill`        | `PodChaos/pod-kill`, `mode: one`, Schedule @45s                                          | Replicas, PDB, Service endpoint churn.                                                                                                                                         |
| 2   | `cnpg-primary-kill`    | one-shot `PodChaos`, selector `cnpg.io/instanceRole: primary`, repeated as health allows | **The headline.** A real failover: promotion, `-rw` repointing, `EnableRetryOnFailure` riding it out. P2 and P3 are decided here.                                              |
| 3   | `db-network-partition` | `NetworkChaos/partition`, 20s bursts                                                     | A distinct failure mode from 2: the database is _up_ but unreachable, so Npgsql sees timeouts rather than resets. Tests `Timeout=60` and the retry policy, not failover.       |
| 4   | `rollout`              | `kubectl rollout restart`                                                                | Zero-downtime rolling upgrades: `preStop`, `terminationGracePeriodSeconds`, `minReadySeconds`.                                                                                 |
| 5   | `drain`                | `kubectl drain --timeout=120s`                                                           | That the PodDisruptionBudget lets a node drain at all. **A drain that times out is the failure.** `run.sh` uncordons either way so the cluster is healthy before verification. |

## 6. Load generator

`src/Vfps.StressTests/ResilienceTests.cs`. It is marked `[Fact(Explicit = true)]`, so a plain
`dotnet test` - at the solution level or on this project - **skips it**: it needs a live kind cluster
with Chaos Mesh and CloudNativePG behind it and takes the better part of twenty minutes, so it should
only ever run on purpose. The Job opts in with `-explicit only`, alongside
`-trait Category=Resilience`.

A skipped explicit test is reported as _skipped_ rather than _not discovered_, so the assembly still
exits 0 and a solution-wide `dotnet test` does not fail on it. That also means forgetting
`-explicit only` would give a green Job that ran nothing - which is precisely what `run.sh`'s
timeline guard catches: a skipped test emits no CSV, and `collect` fails the run without one.

It runs as a Job in its own namespace (`vfps-loadgen`) and reaches the service at
`dns:///vfps-headless.vfps.svc.cluster.local:8081` - the only way to exercise the client-side
round-robin load balancing that
[Running more than one replica](../deployment/production.md#running-more-than-one-replica)
recommends. A ClusterIP Service balances connections rather than requests, so one long-lived HTTP/2
connection would pin the whole run to a single replica and make scenario 1 far easier to pass than
it should be.

Phases, all driven by `RESILIENCE_*` environment variables:

1. **Init** - create the namespace, tolerating `AlreadyExists`, and a fresh collision namespace for P4.
2. **Load** - a fixed offered rate for the full window. Each iteration `Create`s a fresh GUID;
   successful pairs go into a bounded reservoir (`PseudonymLedger`, Algorithm R, 2,000 entries).
3. **Settle** - a quiet period so a just-promoted primary has caught up. P2/P3 are zero-tolerance, so
   they must never be able to fire on a cluster that is merely still converging.
4. **Verify** - replay the reservoir: re-`Create` each original value and compare the pseudonym (P2);
   `Get` each pseudonym and compare the original value (P3). `NotFound` on the `Get` is the clearest
   possible signal of a lost write.
5. **Assert** - P2/P3/P4 exactly, P1 against the budget, plus guards that the run served real traffic
   and the ledger is non-empty, so an empty run cannot pass vacuously.

### No load-testing framework

This is not really a load test: P2/P3 need a ledger of issued pseudonyms recorded during traffic and
replayed afterwards, which no load framework provides, so that part is bespoke either way. What is
left - "issue N requests per second for M minutes and count failures" - is a `PeriodicTimer` and a
semaphore. The parts of a framework that would earn their keep (ramping profiles, distributed
agents, HTML reports) are exactly the parts this test does not use, and writing it directly means
reusing `Vfps.Protos`, the existing `GrpcChannel` setup, xunit and AwesomeAssertions. NBomber, the
obvious candidate, has also been proprietary since its License Agreement 3.0 (2025-09-01); only v4
and earlier are Apache-2.0.

`Vfps.StressTests` contains only the resilience test and takes no third-party dependency beyond
xunit, AwesomeAssertions and the gRPC client it shares with the application. The name is a leftover;
renaming it would churn the Dockerfile, the published `ghcr.io/miracum/vfps/stress-test` image path
and the Job manifest.

### What is machine-gated vs. human-diagnosed

Per-scenario error attribution needs the load generator and the chaos driver to agree on a clock. The
split instead:

- **Gated:** the global P1 budget, and P2/P3 exactly.
- **Diagnosed from artifacts:** `load-timeline.csv` (per-second ok/failed/shed/latency, lifted out of
  the Job's pod logs) correlated against `chaos-timeline.csv` (written by `run.sh` as it applies and
  removes each scenario).

Per-scenario budgets are a reasonable follow-up once the baseline is understood.

## 7. Running it

```bash
# everything, on a throwaway kind cluster
./tests/chaos/ha/run.sh all

# or in stages
./tests/chaos/ha/run.sh up
./tests/chaos/ha/run.sh scenarios
./tests/chaos/ha/run.sh collect
./tests/chaos/ha/run.sh down
```

Requires `kind`, `kubectl`, `helm`, `envsubst` and `docker`, and the two images built locally:

```bash
docker buildx build --load -t ghcr.io/miracum/vfps:ci .
docker buildx build --load --target=stress-test -t ghcr.io/miracum/vfps/stress-test:ci .
```

On Linux, `run.sh` also refuses to start below kind's recommended inotify limits
(`fs.inotify.max_user_instances=512`, `fs.inotify.max_user_watches=524288`). The four nodes share
the host's budget, and at the common default of 128 instances setup fails with pods crash-looping on
"too many open files". The CI workflow raises both before it runs.

A plain `dotnet test Vfps.slnx` is unaffected by any of this - the resilience test is explicit and
gets skipped.

In CI it is `workflow_dispatch` plus a weekly schedule. The dispatch form takes `image-tag` (test a
released image rather than building from the checkout), `scenarios`, `rate-per-second` and
`max-outage-seconds`.

### On a pull request

Not on every PR - it takes the best part of an hour, and a chaos test that gates merges is a chaos
test that gets disabled. **Apply the `ha-chaos` label** to opt a PR in; it then runs on every push
until the label is removed, and `cancel-in-progress` supersedes a run when you push again.

A labelled PR gets a trimmed set - `baseline,vfps-pod-kill,cnpg-primary-kill` with shorter durations,
about 6 minutes of load against the weekly run's 17. That keeps the baseline it needs to mean
anything and the CloudNativePG failover that decides P2/P3, and leaves the rollout, partition and
drain scenarios - the slowest, and the least likely to regress from an application change - to the
weekly run. A `scenarios` input always wins over this.

Requiring a label also means a forked PR cannot spend an hour of runner time unless a maintainer asks
for it.

### P1 is gated on durations, not a failure rate

A rate is a function of run length. The same single failover measured **9.5%** across the
six-minute trimmed run and would have measured **3.4%** across the seventeen-minute weekly one -
identical service behaviour, opposite verdicts, decided by nothing but which scenario set happened to
run. So P1 is two durations instead:

| Gate                                 | Default          | Why                                                                                                                                                                                                                                                   |
| ------------------------------------ | ---------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `RESILIENCE_MAX_OUTAGE_SECONDS`      | 30               | Longest run of consecutive seconds in which load was offered and nothing succeeded. Run-length independent, so it means the same thing on both scenario sets, and it is the number an operator actually cares about: _how long was it down?_          |
| `RESILIENCE_MAX_UNAVAILABLE_SECONDS` | 150 (60 on a PR) | Total failure-equivalent seconds, `(failed + shed) / rate`. Catches chronic flakiness that never blacks out a whole second and so never trips the gate above. Scales with the number of disruptions, hence the smaller allowance for the trimmed run. |

!!! note "Both defaults are provisional"

    Set at roughly 2x the first two observed CI runs (16s longest outage, 34s total across two
    disruptions). They are a starting point to be revised as runs accumulate, not a measurement -
    but revise them _as durations_. Reverting to a percentage would reintroduce the run-length
    coupling above.

A single-primary PostgreSQL failover costs an outage by construction: the primary dies, a standby is
promoted, `-rw` repoints, and clients reconnect. The gate is on that outage staying bounded, not on
it being absent. Driving it towards zero is a different architecture - a pooler in front that can
hold connections across a switchover - not a tuning exercise.

To see the ambient floor on an undisturbed cluster:

```text
workflow_dispatch -> scenarios: baseline
```

## 8. Artifacts

Uploaded whatever the outcome, once the run gets as far as `collect`: `resilience.log`,
`load-timeline.csv`, `chaos-timeline.csv`, `pods.txt`, `events.txt`, `cnpg-cluster.yaml` (the live
status, including replication state), `cnpg-instances.log`, `vfps-api.log`, and a full
`cluster-dump/`. If the `cnpg` kubectl plugin happens to be installed, `cnpg-report.zip` too - its
bundle is the first thing to open after a P2 or P3 violation. On failure, `run.sh` also writes
`failures.txt` (the reasons `summary()` collected). The workflow adds `run.log` (`run.sh`'s own
output, teed rather than left to live only in the Actions log) and, on failure, `issue-report.md`
(below). A run that fails during setup has only `run.log`.

A chaos failure you cannot reconstruct after the cluster is gone is a chaos failure you will end up
ignoring.

### Filing an issue on failure

A red **schedule** or **`workflow_dispatch`** run opens (or updates, via
[`micalevisk/last-issue-action`](https://github.com/micalevisk/last-issue-action) plus
[`peter-evans/create-issue-from-file`](https://github.com/peter-evans/create-issue-from-file) - the
same pair the link checker in miracum/.github's `standard-schedule.yaml` uses) an issue labelled `report, automated issue, ha chaos testing`, built from `issue-report.md`: the
`failures.txt` reasons if any, the last 200 lines of `run.log`, and the last 60 lines of
`resilience.log` if the Job got that far, plus a link to the full `ha-chaos-artifacts` artifact.

Not on a pull request: a labelled PR's failure is already visible on the PR itself, and filing an
issue on every push to it would just be noise.

### Why the timeline comes out through stdout

`kubectl cp` is the obvious alternative and does not work here. It shells out to `tar` via
`kubectl exec`, which needs a **running** container - and the Job's pod terminates at exactly the
moment the timeline becomes complete, because finishing the test is what ends the container. There is
also no file to copy: the test writes the CSV to stdout between markers and never touches the
filesystem.

Container stdout is persisted by the kubelet and stays readable through `kubectl logs` long after the
container has exited, which is the property that matters. Getting a real file out instead would mean
a PVC plus a second pod to mount it after the Job ends - a lot of moving parts for ~40 KB that is
already being captured in `resilience.log` regardless.

The test emits the timeline **before** it asserts, so the CSV is present even for a run that failed
P1, P2 or P3 - which is the run you actually want it for.

## 9. Risks

1. **Runner capacity.** A 4-node kind cluster, the CNPG operator, three PostgreSQL instances, Chaos
   Mesh's controller and daemons, three vfps replicas and a load generator on a 4-vCPU / 16 GB runner
   is the main feasibility question. The Chaos Mesh dashboard is disabled for this reason. If it is
   tight, `RESILIENCE_RATE_PER_SECOND` is the first dial to turn down - P2/P3 need traffic, not
   throughput.
2. **CNPG API drift.** The `postgresql.synchronous` stanza replaced `minSyncReplicas`/
   `maxSyncReplicas`, and `cnpg.io/instanceRole` replaced the deprecated `role` label in CNPG 1.24.
   `run.sh` fails loudly rather than silently if it cannot find a pod labelled as the primary, and
   polls `.status.readyInstances` rather than waiting on a condition name that has changed across
   versions.
3. **`NetworkChaos` on kind** needs the chaos daemon to manipulate pod network namespaces, which is
   why `run.sh` points it at kind's containerd socket.

## 10. Deliberately out of scope

- **Batch resilience.** On master a batch killed mid-processing restarts from row 0 _by design_ -
  resumable batches exist only on the unmerged `resumable-csv` branch - so a test asserting
  otherwise would fail correctly and tell us nothing. Revisit if that lands.
- **S3 / object storage**, which batches need and nothing else does.
- **NetworkPolicy.** The chart can render one; enabling it here would require allowing the
  cross-namespace loadgen traffic. A follow-up scenario of its own.
- **The admin UI.** Blazor Server circuits under failover are a Playwright problem, not a
  load-generator one.

## 11. Files

```text
.github/workflows/ha-chaos.yaml
tests/chaos/ha/run.sh                          # the driver
tests/chaos/ha/kind-config.yaml
tests/chaos/ha/cnpg-cluster.yaml
tests/chaos/ha/vfps-ha-values.yaml
tests/chaos/ha/loadgen-job.yaml
tests/chaos/ha/chaos/vfps-pod-kill.yaml
tests/chaos/ha/chaos/cnpg-primary-kill.yaml
tests/chaos/ha/chaos/db-network-partition.yaml
src/Vfps.StressTests/ResilienceTests.cs
src/Vfps.StressTests/Resilience/ResilienceOptions.cs
src/Vfps.StressTests/Resilience/PseudonymLedger.cs
src/Vfps.StressTests/Resilience/OpenModelLoadRunner.cs
```

Chaos is driven from outside the cluster with the runner's own kubeconfig, so nothing in the
cluster needs RBAC to create chaos objects, and the load generator image carries no `kubectl`.
