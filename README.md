# Wolverine repros: commit failures, multiplied retries, and actor reminders in Bobcat specs

**TL;DR:** This repository reproduces four gaps in Wolverine 7.3.0. They turned up while building [CritterCabs](https://github.com/erikshafer/CritterCabs), a reference project for the Critter Stack.

1. **[`src/OnCommitFailed`](src/OnCommitFailed)**: an `OnCommitFailed` method on a saga or an actor never runs, and nothing says so. *Issue: [JasperFx/wolverine#6898](https://github.com/JasperFx/wolverine/issues/6898).*
2. **[`src/MultipliedRetries`](src/MultipliedRetries)**: one application-wide `RetryTimes(2)` runs the work 9 times, not 3, when an HTTP endpoint relays with `InvokeAsync()`. *Issue: [JasperFx/wolverine#6899](https://github.com/JasperFx/wolverine/issues/6899).*
3. **[`src/ShareClockReminders`](src/ShareClockReminders)**: `WhenTimePasses` returns before an actor's reminder is handled when the host calls `ShareClock()`. *Issue: [JasperFx/wolverine#6900](https://github.com/JasperFx/wolverine/issues/6900).*
4. **[`src/ResetReminders`](src/ResetReminders)**: after `WolverineSpec.ResetAsync()`, an actor's reminder from the specification before still fires. *Issue: [JasperFx/wolverine#6901](https://github.com/JasperFx/wolverine/issues/6901).*

Each project is a small set of tests. A test that shows a gap **fails today and passes once Wolverine is fixed**. The tests beside it are the comparison.

A fifth gap from the same work, Bobcat.TUnit reporting a specification with wrongs as passed, has its own repository: [bobcat-tunit-false-green-and-readmodel-wait-repro](https://github.com/erikshafer/bobcat-tunit-false-green-and-readmodel-wait-repro).

## What you need

- The .NET 11 SDK (`global.json` asks for 11.0.100 or a later 11.0 feature band).
- Docker, running. The tests start and remove their own PostgreSQL 19 with Testcontainers. `src/MultipliedRetries` needs no database.

## Running it

```powershell
./run.ps1                                              # all four, on 7.3.0
./run.ps1 -Repro OnCommitFailed,MultipliedRetries
./run.ps1 -WolverineVersion 7.4.0 -MartenVersion 10.6.0
```

```bash
./run.sh
./run.sh --repro OnCommitFailed,MultipliedRetries
./run.sh --wolverine 7.4.0 --marten 10.6.0
```

Each script builds and runs the projects it is asked for, and then prints what to look for. Plain `dotnet` works too: `dotnet test --project src/OnCommitFailed`.

Every package version is one MSBuild property, with its default in [`Directory.Build.props`](Directory.Build.props): `WolverineVersion` (7.3.0), `MartenVersion` (10.5.0), `BobcatVersion` (1.5.2), `TUnitVersion` (1.95.9) and `TestcontainersVersion` (4.17.0). Each set of versions builds into its own folder under `artifacts/`. Wolverine's main branch, and so 7.4, needs Marten 10.6.0 or later.

## What it prints

Run on 2026-12-22, with SDK 11.0.101 and `postgres:19.0`. "Main" is a build of Wolverine's main branch at [`81afd16`](https://github.com/JasperFx/wolverine/commit/81afd16300903b99bf25b8514b90e0783a37ea05), with Marten 10.6.0.

| Project | Test | 7.3.0 | Main |
|---|---|---|---|
| OnCommitFailed | `it_runs_on_an_ordinary_handler` | passed | passed |
| | `it_runs_on_a_document_saga` | **failed** | **failed** |
| | `it_runs_on_an_event_sourced_saga` | **failed** | **failed** |
| | `it_runs_on_an_event_sourced_actor` | **failed** | **failed** |
| MultipliedRetries | `invoking_the_handler_runs_it_3_times` | passed | passed |
| | `posting_to_an_endpoint_that_relays_runs_it_3_times` | **failed**, 9 | **failed**, 9 |
| | `the_same_without_global_policies_on_endpoints_runs_it_3_times` | passed | passed |
| ShareClockReminders | `a_reminder_is_handled_when_time_passes_on_a_host_that_calls_ShareClock` | **failed** | **failed** |
| | `a_reminder_is_handled_when_time_passes_on_a_host_that_registers_the_clock_itself` | passed | passed |
| ResetReminders | `a_reminder_is_forgotten_after_ResetAsync` | **failed** | **failed** |
| | `a_reminder_is_forgotten_after_ResetResourceState` | **failed** | passed |

## 1. `OnCommitFailed` on a saga or an actor

Four shapes lose the same race: another session writes first, so the commit fails its version check. The ordinary handler's `OnCommitFailed` runs. On a document saga, an event-sourced saga and an event-sourced actor it is dropped, and the message ends as a dead letter.

**The likely cause, from reading the source:** `HandlerChain` wraps its commit with `CommitFailureFrame.Wrap()`. `SagaChain.DetermineFrames()` builds its own frames, commit included, and never calls it.

## 2. An application-wide retry behind a relaying endpoint

Since 7.2, `opts.Policies.OnException<T>()` applies to HTTP endpoints as well as message handlers. An endpoint that calls `bus.InvokeAsync()` gets the rule twice: `InvokeAsync()` uses up the retries, and then the endpoint retries the whole request. `ApplyGlobalErrorPolicies = false` is the way out today. This may be judged as intended, in which case a warning in the docs is the fix.

## 3. `WhenTimePasses` on a host that calls `ShareClock()`

The step returns before the reminder is handled, and the slot's own poll fires it up to a second later.

**The cause, from reading the source:** `TrackedSession` plays an actor's reminders only when the application's clock is the same object as the session's. `ShareClock()` registers an `AmbientClockTimeProvider`, which reads the clock that `WhenTimePasses` moves but is another object. A host that registers that clock itself passes.

## 4. Reminders after `ResetAsync()`

`ResetAsync()` deletes the reminder's row, and the slot keeps the reminder in memory. The next specification that uses the same actor id gets a reminder nobody set.

[Issue 6875](https://github.com/JasperFx/wolverine/issues/6875) was the same fault in `IHost.ResetResourceState()`, and [PR 6880](https://github.com/JasperFx/wolverine/pull/6880) fixed it there for 7.4. `WolverineSpec.ResetAsync()` clears the message stores directly, so that fix doesn't reach it.

## Testing a fix

[`nuget.config`](nuget.config) restores from nuget.org and from `local-packages/`. Pack Wolverine's projects into `local-packages/` with a version of your own, such as `-p:Version=7.4.0-local1`, then pass that version: `./run.ps1 -WolverineVersion 7.4.0-local1 -MartenVersion 10.6.0`. Use a new version for each attempt, since NuGet does not restore one that it already has in its cache.

The projects to pack are Wolverine, Wolverine.Analyzers, Wolverine.RuntimeCompilation, Wolverine.RDBMS, Wolverine.Postgresql, Wolverine.Marten, Wolverine.Actors, Wolverine.Http and Wolverine.Bobcat.
