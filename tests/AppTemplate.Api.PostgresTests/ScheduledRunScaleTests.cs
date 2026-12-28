using System.Diagnostics;
using System.Globalization;
using System.Net;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace AppTemplate.Api.PostgresTests;

/// <summary>
/// Very many waiting runs. It checks how the database reads them, which already shows with 100,000. To measure the times
/// with a million, which takes minutes, set <c>SCALE_RUNS=1000000</c> and read the test's output.
/// </summary>
public sealed class ScheduledRunScaleTests(PostgresContainerFixture postgres) : ScheduledRunTestBase(postgres)
{
    /// <summary>
    /// $N$ waiting runs: 1 in 10 is late, about a note, as after a long stop; the others are for later, about grouped
    /// notes, 1 in 100 of them in team:a. Then 1 done run for every 10 waiting. Ids ascend, as the app's own do.
    /// </summary>
    /// <remarks>The indexes are dropped first and built at the end, and foreign keys are not checked: several times faster.</remarks>
    private const string Fill = """
        SET session_replication_role = replica;
        SET maintenance_work_mem = '256MB';
        CREATE TEMP TABLE dropped AS
            SELECT indexname, indexdef FROM pg_indexes WHERE tablename IN ('History', 'ScheduledRuns') AND indexname LIKE 'IX%';
        DO $$ DECLARE i record; BEGIN FOR i IN SELECT * FROM dropped LOOP EXECUTE format('DROP INDEX %I', i.indexname); END LOOP; END $$;
        CREATE FUNCTION pg_temp.id_of(i int) RETURNS text LANGUAGE sql IMMUTABLE AS $$ SELECT '00000000-0000-7000-8000-' || lpad(to_hex(i), 12, '0') $$;

        INSERT INTO "Notes" SELECT pg_temp.id_of(i)::uuid, 'note', false, 1 FROM generate_series(1, $N$ / 10) i;

        INSERT INTO "History" ("Id", "AggregateType", "AggregateId", "AggregateVersion", "EventType", "EventVersion", "Payload", "OccurredAt", "ExecutionId", "Action", "Channel", "AccessGroups")
        SELECT i, CASE WHEN i <= $N$ / 10 THEN 'Note' ELSE 'GroupedNote' END, pg_temp.id_of(i), 1, 'schedule.run_planned', 1, '{}', now(), pg_temp.id_of(i)::uuid, 'fill', 'http',
            CASE WHEN i <= $N$ / 10 THEN NULL WHEN i % 100 = 0 THEN 'team:a' ELSE 'team:' || (i % 500) END
        FROM generate_series(1, $N$ + $N$ / 10) i;
        SELECT setval(pg_get_serial_sequence('"History"', 'Id'), $N$ + $N$ / 10);

        INSERT INTO "ScheduledRuns" ("Id", "SubjectType", "SubjectId", "Purpose", "OpenKey", "PlannedByHistoryId", "Action", "InputVersion", "Input", "Group", "Why", "DueRule",
            "DueAt", "ReadyAt", "OnPause", "State", "Attempts", "Failures", "FirstStartedAt", "CompletedAt")
        SELECT pg_temp.id_of(i)::uuid, CASE WHEN i <= $N$ / 10 THEN 'Note' ELSE 'GroupedNote' END, pg_temp.id_of(i), 'stamp', CASE WHEN i <= $N$ THEN pg_temp.id_of(i) END, i,
            'fixture_stamp_planned_note', 1, '{"noteId":"' || pg_temp.id_of(i) || '","text":"stamped"}', 'test', 'Nobody stamped the note', '1 day after saving',
            due, due, 'KeepDate', CASE WHEN i <= $N$ THEN 'Planned' ELSE 'Done' END, 0, 0, done, done
        FROM generate_series(1, $N$ + $N$ / 10) i,
            LATERAL (SELECT now() + (CASE WHEN i <= $N$ / 10 THEN -i - 60 ELSE i * 30 END) * interval '1 second' AS due,
                CASE WHEN i > $N$ THEN now() - interval '30 days' END AS done) dates;

        DO $$ DECLARE i record; BEGIN FOR i IN SELECT * FROM dropped LOOP EXECUTE i.indexdef; END LOOP; END $$;
        DROP TABLE dropped;
        """;

    private static readonly int Waiting = int.Parse(Environment.GetEnvironmentVariable("SCALE_RUNS") ?? "100000", CultureInfo.InvariantCulture);

    [Fact]
    public async Task VeryManyWaiting_ClaimUsesIndexes_AndTheListReadsHistoryOnce()
    {
        await using var db = NewContext();
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));
        var clock = Stopwatch.StartNew();
        var fill = Fill.Replace("$N$", Waiting.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        await db.Database.ExecuteSqlRawAsync(fill.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal), Ct);
        await db.Database.ExecuteSqlRawAsync("VACUUM ANALYZE \"Notes\", \"History\", \"ScheduledRuns\"", Ct);
        Report("fill", clock);

        Commands.Seen = [];
        clock.Restart();
        (await WorkerOf(Host).RunOnceAsync(Ct)).ShouldBe(10);
        Report("one round of the worker, 10 runs", clock);
        var claims = Commands.Seen;
        (await StampsOf()).ShouldBe(10);

        // The looks for groups and due runs, the group's limit and the two halves of the claim, at least.
        claims.Count.ShouldBeGreaterThanOrEqualTo(5);
        (await Explain(claims)).Where(p => p.Contains("Seq Scan on \"ScheduledRuns\"", StringComparison.Ordinal)).ShouldBeEmpty();

        await List("administrator", Waiting + (Waiting / 10));
        var member = TestUsers.Insert(db, "member", Role.Member);
        Services.GetRequiredService<TestAccessGroups>().Set(member, "team:a");
        TestAuth.SignIn(Client, member);
        await List("member of one group", Waiting / 100);
    }

    private async Task List(string who, int total)
    {
        // The first call of a query compiles it, which has nothing to do with the number of runs.
        await Query("list_scheduled_runs", new { subjectId = Guid.NewGuid() });
        Commands.Seen = [];
        var clock = Stopwatch.StartNew();

        var (status, body) = await Query("list_scheduled_runs", new { });

        Report($"list, {who}, {total} runs", clock);
        status.ShouldBe(HttpStatusCode.OK, body.ToString());
        body.GetProperty("total").GetInt32().ShouldBe(total);
        body.GetProperty("items").GetArrayLength().ShouldBe(25);
        Commands.Seen.Count.ShouldBe(2);

        // A SubPlan is a look into history for each run: 24 seconds with a million.
        (await Explain(Commands.Seen)).Where(p => p.Contains("SubPlan", StringComparison.Ordinal)).ShouldBeEmpty(who);
    }

    private async Task<List<string>> Explain(List<(string Sql, List<object?> Values, List<string> Names)> commands)
    {
        await using var db = NewContext();
        await db.Database.OpenConnectionAsync(Ct);
        List<string> plans = [];
        foreach (var (sql, values, names) in commands)
        {
            await using var command = (NpgsqlCommand)db.Database.GetDbConnection().CreateCommand();
            command.CommandText = "EXPLAIN " + sql;
            command.Parameters.AddRange(values.Zip(names, (value, name) => new NpgsqlParameter(name, value ?? DBNull.Value)).ToArray());
            await using var reader = await command.ExecuteReaderAsync(Ct);
            List<string> lines = [sql];
            while (await reader.ReadAsync(Ct))
            {
                lines.Add(reader.GetString(0));
            }

            plans.Add(string.Join(Environment.NewLine, lines));
        }

        return plans;
    }

    private static void Report(string what, Stopwatch clock)
        => TestContext.Current.TestOutputHelper?.WriteLine($"{what}: {clock.ElapsedMilliseconds} ms");
}
