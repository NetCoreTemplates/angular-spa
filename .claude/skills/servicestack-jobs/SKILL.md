---
name: servicestack-jobs
description: Run work outside of a request with ServiceStack Background Jobs. Use for sending emails, slow or retryable work, calling unreliable external services, scheduled or recurring tasks like nightly cleanups, or when tempted to use Task.Run, a Timer or a BackgroundService.
---

# ServiceStack Background Jobs

`AGENTS.md` has the rules for this project. Follow it where it differs from this skill.

Jobs are saved in a database, so they survive restarts and are retried when they fail. Use them instead of `Task.Run`, timers or a new `BackgroundService`. They're configured in `MyApp/Configure.BackgroundJobs.cs`.

## 1. Write a command

Add a command and its arguments to `MyApp.ServiceInterface/`. No registration is needed:

```csharp
using Microsoft.Extensions.Logging;
using MyApp.ServiceModel;
using ServiceStack;
using ServiceStack.Data;
using ServiceStack.Jobs;
using ServiceStack.OrmLite;

namespace MyApp.ServiceInterface;

public class CancelBookings
{
    public int OlderThanDays { get; set; }
}

public class CancelBookingsCommand(ILogger<CancelBookingsCommand> logger, IBackgroundJobs jobs,
    IDbConnectionFactory dbFactory) : AsyncCommand<CancelBookings>
{
    protected override async Task RunAsync(CancelBookings request, CancellationToken token)
    {
        var log = Request.CreateJobLogger(jobs, logger);
        var before = DateTime.UtcNow.AddDays(-request.OlderThanDays);
        using var db = await dbFactory.OpenDbConnectionAsync(token);
        var count = await db.UpdateOnlyAsync(() => new Booking { Cancelled = true },
            where: x => x.BookingStartDate < before && x.DeletedDate == null
                && (x.Cancelled == null || x.Cancelled == false), token: token);
        log.LogInformation("Cancelled {Count} bookings", count);
    }
}
```

- **Make it safe to run more than once.** A job that throws is run again, up to 2 more times by default
- Throw when it fails. Catching the exception marks the job as completed
- Pass ids and simple values in the arguments, which are saved as JSON. Load the data in the command, as it may have changed
- A job has no signed in user unless it's queued with a `UserId`. Check access in the API that queues it
- Inject dependencies in the constructor. There is no `Db` property
- In a query, `x.Cancelled != true` doesn't match rows where it's `null`, so check for both as above
- If it has no arguments, extend `AsyncCommand` and override `RunAsync(CancellationToken token)`. Queue it with `jobs.EnqueueCommand<MyCommand>()`

## 2. Queue it

Inject `IBackgroundJobs` where it's needed:

```csharp
public class CancelServices(IBackgroundJobs jobs) : Service
{
    public object Post(CancelOldBookings request)
    {
        var job = jobs.EnqueueCommand<CancelBookingsCommand>(new CancelBookings { OlderThanDays = 30 });
        return new CancelOldBookingsResponse { JobId = job.Id };
    }
}
```

The API returns before the job runs, so its response can't include the result. Queue the job after saving the data it needs.

Pass options as the 2nd argument, e.g. `new() { RunAfter = DateTime.UtcNow.AddHours(1) }`:

| Option | Use |
|---|---|
| `RunAfter` | Run it later |
| `RetryLimit` | Change how many times a failed job is retried. Use `0` if it must not run twice |
| `TimeoutSecs` | Change how long it can run before it's cancelled |
| `Worker` | Run jobs with the same worker name one at a time |
| `DependsOn` | Run it after another job succeeds, using its `Id` |
| `UserId` | Run it as a user, with `Request.GetClaimsPrincipal().GetUserId()` |

To send an email, queue the existing `SendEmailCommand` with a `SendEmail`. It needs SMTP to be configured.

## 3. Or schedule it

Add it next to the `RecurringCommand` example at the end of `Configure.BackgroundJobs.cs`:

```csharp
jobs.RecurringCommand<CancelBookingsCommand>("Cancel old bookings", Schedule.Cron("0 3 * * *"),
    new CancelBookings { OlderThanDays = 30 });
```

- Cron times are UTC. `Schedule` also has constants like `Schedule.Hourly` and `Schedule.Daily`
- **Arguments are created once, when the App starts.** Calculate dates in the command, as above, not here
- **A new task also runs once as soon as it's first registered**, without waiting for its schedule, so make sure that's safe
- Give each task a unique name

## 4. Verify

Test the command directly, which runs it immediately and throws if it fails:

```csharp
var jobs = app.Services.GetRequiredService<IBackgroundJobs>();
await jobs.RunCommandAsync<CancelBookingsCommand>(new CancelBookings { OlderThanDays = 30 });
```

Also test that running it twice has the same result. In a running App, Admin users can see each job's logs, errors and retries in Background Jobs at `/admin-ui`.

Docs: [background jobs](https://docs.servicestack.net/jobs/usage), [recurring tasks](https://docs.servicestack.net/jobs/recurring-tasks), [retries](https://docs.servicestack.net/jobs/reliability)
