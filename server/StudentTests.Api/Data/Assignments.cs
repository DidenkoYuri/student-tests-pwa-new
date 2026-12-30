using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StudentTests.Api.Models;

namespace StudentTests.Api.Data;

public sealed record AssignmentRequest(string TopicId, Guid? GroupId, string Mode, int? Count, int Minutes, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, int MaxAttempts, bool IncludeMemory = false, Guid? StudentId = null, bool AllUngrouped = false, int MemoryMinutes = 2, int PreviewMinutes = 2);
public sealed record AssignmentRow(Guid Id, string TopicId, string Title, Guid? GroupId, string GroupName, string Mode, int? Count, int Minutes, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, int MaxAttempts, bool IncludeMemory, Guid? StudentId, int MemoryMinutes, int PreviewMinutes);
public sealed record AssignmentProgress(Guid Id, int AttemptsUsed, bool HasActiveAttempt);
public sealed record AssignmentSession(Guid Id, Guid AssignmentId, Guid StudentId, DateTimeOffset Deadline, string Answers, bool Paused, bool Finished, bool Consumed);
public sealed record AssignmentFinishRow(bool Paused, bool Finished, DateTimeOffset Deadline, string Answers);
public sealed record MemoryAssignmentResult(int? FacesCorrect, int? PlatesCorrect);
public sealed record CheckpointRequest(List<JsonElement> Answers);
public sealed record AttemptLimitRequest(int MaxAttempts);
public sealed record QuestionCountRequest(int? Count);
public sealed record StartAssignmentRequest(int? Count = null);
public sealed record MemoryStartResponse(bool Memory, string Mode, Guid RunId, DateTimeOffset Deadline);
public sealed record StudentAssignmentResponse(Guid Id, string TopicId, string Title, Guid? GroupId, string GroupName,
    string Mode, int? Count, int Minutes, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, int MaxAttempts,
    bool IncludeMemory, Guid? StudentId, int MemoryMinutes, int PreviewMinutes, int AttemptsUsed, bool HasActiveAttempt);
public sealed record MonitorRow(string StudentId, string Name, string Login, Guid? SessionId, string? Status, int Answered, int Total, DateTimeOffset? Deadline);
public static class Assignments
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static Task Initialize(AppDbContext db) => db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS test_assignments (
          id uuid PRIMARY KEY, teacher_id uuid NOT NULL, topic_id text NOT NULL,
          group_id uuid NOT NULL REFERENCES study_groups(id) ON DELETE CASCADE,
          mode text NOT NULL, question_count int, minutes int NOT NULL,
          starts_at timestamptz, ends_at timestamptz, max_attempts int NOT NULL
        );
        CREATE TABLE IF NOT EXISTS memory_assignment_runs (
          id uuid PRIMARY KEY, assignment_id uuid NOT NULL REFERENCES test_assignments(id) ON DELETE CASCADE,
          student_id uuid NOT NULL REFERENCES "Users"("Id") ON DELETE CASCADE,
          deadline timestamptz NOT NULL, finished boolean NOT NULL DEFAULT false
        );
        ALTER TABLE memory_assignment_runs ADD COLUMN IF NOT EXISTS started_at timestamptz NULL;
        ALTER TABLE test_assignments ADD COLUMN IF NOT EXISTS include_memory boolean NOT NULL DEFAULT true;
        ALTER TABLE test_assignments ADD COLUMN IF NOT EXISTS memory_minutes int NOT NULL DEFAULT 2;
        ALTER TABLE test_assignments ADD COLUMN IF NOT EXISTS preview_minutes int NOT NULL DEFAULT 2;
        ALTER TABLE test_assignments ALTER COLUMN group_id DROP NOT NULL;
        ALTER TABLE test_assignments ADD COLUMN IF NOT EXISTS student_id uuid REFERENCES "Users"("Id") ON DELETE CASCADE;
        DO $$ BEGIN
          IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='assignment_single_target') THEN
            ALTER TABLE test_assignments ADD CONSTRAINT assignment_single_target CHECK ((group_id IS NULL) <> (student_id IS NULL));
          END IF;
        END $$;
        CREATE TABLE IF NOT EXISTS assignment_sessions (
          id uuid PRIMARY KEY REFERENCES secure_quiz_sessions(id) ON DELETE CASCADE,
          assignment_id uuid NOT NULL REFERENCES test_assignments(id) ON DELETE CASCADE,
          student_id uuid NOT NULL REFERENCES "Users"("Id") ON DELETE CASCADE,
          deadline timestamptz NOT NULL, answers text NOT NULL DEFAULT '[]',
          paused boolean NOT NULL DEFAULT false, finished boolean NOT NULL DEFAULT false,
          consumed boolean NOT NULL DEFAULT false
        );
        """);
    static Guid User(HttpContext http) => Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    public static void Map(WebApplication app)
    {
        var teacher = app.MapGroup("/api/teacher/assignments").RequireAuthorization("Supervisor").WithTags("Назначения");
        teacher.MapGet("", async (HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            var id = User(http);
            return await db.Database.SqlQuery<AssignmentRow>($"""
                SELECT a.id AS "Id", a.topic_id AS "TopicId", COALESCE(t."Title", 'Память') AS "Title", a.group_id AS "GroupId", a.student_id AS "StudentId", COALESCE(g.name,u."DisplayName") AS "GroupName",
                a.mode AS "Mode", a.question_count AS "Count", a.minutes AS "Minutes", a.starts_at AS "StartsAt",
                a.ends_at AS "EndsAt", a.max_attempts AS "MaxAttempts", a.include_memory AS "IncludeMemory", a.memory_minutes AS "MemoryMinutes", a.preview_minutes AS "PreviewMinutes"
                FROM test_assignments a LEFT JOIN study_groups g ON g.id=a.group_id LEFT JOIN "Users" u ON u."Id"=a.student_id LEFT JOIN "Topics" t ON t."Id"=a.topic_id
                WHERE a.group_id = ANY({await AccessHierarchy.Groups(db, http.User, ct)}) OR (a.student_id IS NOT NULL AND {http.User.IsInRole("teacher")}) ORDER BY a.id
                """).ToListAsync(ct);
        });
        teacher.MapPost("", async (AssignmentRequest r, HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            var id = User(http);
            if ((r.IncludeMemory || r.Mode is "extended" or "memory" or "memory_faces" or "memory_plates") && !await MemorySettings.Enabled(db, ct))
                return Results.Conflict(new { message = "Тест «Память» выключен." });
            if (r.Mode is not ("normative" or "full" or "extended" or "memory" or "memory_faces" or "memory_plates") || r.Minutes is < 1 or > 1440 || r.MemoryMinutes is < 1 or > 1440 || r.PreviewMinutes is < 1 or > 1440 ||
                r.MaxAttempts is < 0 or > 100 || (r.Mode is not ("full" or "memory" or "memory_faces" or "memory_plates") && r.Count is not > 0) ||
                (r.StartsAt.HasValue && r.EndsAt.HasValue && r.StartsAt >= r.EndsAt))
                return Results.BadRequest(new { message = "Проверьте параметры назначения." });
            if ((Convert.ToInt32(r.GroupId.HasValue) + Convert.ToInt32(r.StudentId.HasValue) + Convert.ToInt32(r.AllUngrouped) != 1 ||
                (r.AllUngrouped && !http.User.IsInRole("teacher")) ||
                (r.StudentId.HasValue && !await db.Users.AnyAsync(u => u.Id == r.StudentId && u.StudyGroupId == null, ct)) ||
                (r.Mode is not ("memory" or "memory_faces" or "memory_plates") && !await db.Topics.AnyAsync(t => t.Id == r.TopicId && t.IsActive, ct)) ||
                (r.GroupId.HasValue && !(await AccessHierarchy.Groups(db, http.User, ct)).Contains(r.GroupId.Value)) ||
                (r.StudentId.HasValue && (!http.User.IsInRole("teacher") || !await db.Users.AnyAsync(u => u.Id == r.StudentId && u.Role == "student", ct)))))
                return Results.NotFound(new { message = "Тест или получатель не найдены." });
            var key = Guid.NewGuid();
            int? count = r.Mode is "full" or "memory" or "memory_faces" or "memory_plates" ? null : r.Count;
            var topicId = r.Mode is "memory" or "memory_faces" or "memory_plates" ? "__memory__" : r.TopicId;
            if (r.AllUngrouped)
            {
                var ids = await db.Users.Where(u => u.Role == "student" && u.StudyGroupId == null).Select(u => u.Id).ToListAsync(ct);
                if (ids.Count == 0) return Results.BadRequest(new { message = "Нет студентов без группы." });
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                foreach (var studentId in ids)
                {
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO test_assignments(id,teacher_id,topic_id,student_id,mode,question_count,minutes,starts_at,ends_at,max_attempts,include_memory,memory_minutes,preview_minutes)
                        VALUES ({Guid.NewGuid()},{id},{topicId},{studentId},{r.Mode},{count},{r.Minutes},{r.StartsAt},{r.EndsAt},{r.MaxAttempts},{r.IncludeMemory},{r.MemoryMinutes},{r.PreviewMinutes})
                        """, ct);
                }
                await tx.CommitAsync(ct);
                return Results.Ok(new { assigned = ids.Count });
            }
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO test_assignments(id,teacher_id,topic_id,group_id,student_id,mode,question_count,minutes,starts_at,ends_at,max_attempts,include_memory,memory_minutes,preview_minutes)
                VALUES ({key},{id},{topicId},{r.GroupId},{r.StudentId},{r.Mode},{count},{r.Minutes},{r.StartsAt},{r.EndsAt},{r.MaxAttempts},{r.IncludeMemory},{r.MemoryMinutes},{r.PreviewMinutes})
                """, ct);
            return Results.Ok(new { id = key });
        });
        teacher.MapPut("/{id:guid}/question-count", async (Guid id, QuestionCountRequest request, HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            if (request.Count is <= 0) return Results.BadRequest();
            var groups = await AccessHierarchy.Groups(db, http.User, ct);
            var mode = request.Count.HasValue ? "normative" : "full";
            var updated = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE test_assignments SET question_count={request.Count}, mode={mode}
                WHERE id={id} AND mode IN ('normative','full') AND
                  (group_id = ANY({groups}) OR (student_id IS NOT NULL AND {http.User.IsInRole("teacher")}))
                """, ct);
            return updated == 0 ? Results.NotFound() : Results.NoContent();
        });
        teacher.MapPut("/{id:guid}/attempt-limit", async (Guid id, AttemptLimitRequest request, HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            if (request.MaxAttempts is < 0 or > 100) return Results.BadRequest(new { message = "Укажите от 0 до 100 попыток. 0 — без ограничений." });
            var groups = await AccessHierarchy.Groups(db, http.User, ct);
            var updated = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE test_assignments SET max_attempts={request.MaxAttempts} WHERE id={id} AND
                  (group_id = ANY({groups}) OR (student_id IS NOT NULL AND {http.User.IsInRole("teacher")}))
                """, ct);
            return updated == 0 ? Results.NotFound() : Results.NoContent();
        });
        teacher.MapDelete("/{id:guid}", async (Guid id, HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            var groups = await AccessHierarchy.Groups(db, http.User, ct);
            var removed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM test_assignments WHERE id={id} AND
                  (group_id = ANY({groups}) OR (student_id IS NOT NULL AND {http.User.IsInRole("teacher")}))
                """, ct);
            return removed == 0 ? Results.NotFound() : Results.NoContent();
        });
        teacher.MapGet("/{id:guid}/monitor", async (Guid id, HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            var owner = User(http);
            var rows = await db.Database.SqlQuery<MonitorRow>($"""
                SELECT u."Id"::text AS "StudentId", u."DisplayName" AS "Name", u."Login",
                COALESCE(s.id,m.id) AS "SessionId", CASE WHEN m.finished THEN 'finished' WHEN m.id IS NOT NULL AND m.deadline < now() THEN 'expired'
                WHEN m.id IS NOT NULL THEN 'active' WHEN s.finished THEN 'finished' WHEN s.paused THEN 'paused'
                WHEN s.id IS NOT NULL AND s.deadline < now() THEN 'expired' WHEN s.id IS NOT NULL THEN 'active' END AS "Status",
                COALESCE(jsonb_array_length(s.answers::jsonb),0) AS "Answered",
                CASE WHEN a.mode IN ('memory_faces','memory_plates') THEN 5 WHEN a.mode='memory' THEN 10 ELSE COALESCE(jsonb_array_length(q.payload::jsonb),0) END AS "Total", COALESCE(s.deadline,m.deadline) AS "Deadline"
                FROM test_assignments a
                JOIN "Users" u ON (u."StudyGroupId"=a.group_id OR u."Id"=a.student_id) AND u."Role"='student' 
                LEFT JOIN LATERAL (SELECT * FROM assignment_sessions x WHERE x.assignment_id=a.id AND x.student_id=u."Id"
                  ORDER BY x.deadline DESC LIMIT 1) s ON true
                LEFT JOIN LATERAL (SELECT * FROM memory_assignment_runs x WHERE x.assignment_id=a.id AND x.student_id=u."Id"
                  ORDER BY x.deadline DESC LIMIT 1) m ON true
                LEFT JOIN secure_quiz_sessions q ON q.id=s.id
                WHERE a.id={id} AND (a.group_id = ANY({await AccessHierarchy.Groups(db, http.User, ct)}) OR (a.student_id IS NOT NULL AND {http.User.IsInRole("teacher")})) ORDER BY u."DisplayName"
                """).ToListAsync(ct);
            return Results.Ok(rows);
        });
        teacher.MapPost("/sessions/{id:guid}/resume", async (Guid id, HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            var groups = await AccessHierarchy.Groups(db, http.User, ct);
            var n = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE assignment_sessions s SET paused=false, deadline=LEAST(COALESCE(a.ends_at,'infinity'::timestamptz), GREATEST(s.deadline,now()) + a.minutes * interval '1 minute')
                FROM test_assignments a WHERE s.id={id} AND s.assignment_id=a.id AND (a.group_id = ANY({groups}) OR (a.student_id IS NOT NULL AND {http.User.IsInRole("teacher")})) AND NOT s.finished AND (a.ends_at IS NULL OR a.ends_at > now())
                """, ct);
            return n == 0 ? Results.NotFound() : Results.NoContent();
        });
        teacher.MapPost("/sessions/{id:guid}/pause", async (Guid id, HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            var groups = await AccessHierarchy.Groups(db, http.User, ct);
            var n = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE assignment_sessions s SET paused=true FROM test_assignments a
                WHERE s.id={id} AND s.assignment_id=a.id AND (a.group_id = ANY({groups}) OR (a.student_id IS NOT NULL AND {http.User.IsInRole("teacher")})) AND NOT s.finished
                """, ct);
            return n == 0 ? Results.NotFound() : Results.NoContent();
        });
        teacher.MapGet("/analytics", async (HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            var students = await AccessHierarchy.Students(db, http.User, ct);
            var details = await db.Attempts.AsNoTracking().Where(a => a.TopicId != null && a.StudentId.HasValue && students.Contains(a.StudentId.Value)).Select(a => a.AnswerDetails).ToListAsync(ct);
            var counts = new Dictionary<string, (int Total, int Correct)>();
            foreach (var raw in details)
            {
                try
                {
                    var answers = JsonSerializer.Deserialize<List<SecureQuiz.Detail>>(raw, Json) ?? [];
                    foreach (var a in answers.Where(a => !a.NeedsReview))
                    {
                        var old = counts.GetValueOrDefault(a.Question);
                        counts[a.Question] = (old.Total + 1, old.Correct + (a.IsCorrect ? 1 : 0));
                    }
                }
                catch (JsonException) { }
            }
            return Results.Ok(counts.Select(x => new { question = x.Key, total = x.Value.Total, correct = x.Value.Correct })
                .OrderBy(x => (double)x.correct / x.total));
        });
        var student = app.MapGroup("/api/assignments").RequireAuthorization().WithTags("Назначения");
        student.MapGet("", async (HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            if (!http.User.IsInRole("student")) return Results.Forbid();
            var id = User(http);
            var rows = await db.Database.SqlQuery<AssignmentRow>($"""
                SELECT a.id AS "Id", a.topic_id AS "TopicId", COALESCE(t."Title", 'Память') AS "Title", a.group_id AS "GroupId", a.student_id AS "StudentId", COALESCE(g.name,recipient."DisplayName") AS "GroupName",
                a.mode AS "Mode", a.question_count AS "Count", a.minutes AS "Minutes", a.starts_at AS "StartsAt",
                a.ends_at AS "EndsAt", a.max_attempts AS "MaxAttempts", a.include_memory AS "IncludeMemory", a.memory_minutes AS "MemoryMinutes", a.preview_minutes AS "PreviewMinutes"
                FROM test_assignments a LEFT JOIN study_groups g ON g.id=a.group_id LEFT JOIN "Users" recipient ON recipient."Id"=a.student_id LEFT JOIN "Topics" t ON t."Id"=a.topic_id
                JOIN "Users" u ON (u."StudyGroupId"=a.group_id OR u."Id"=a.student_id) WHERE u."Id"={id} AND (a.mode IN ('memory','memory_faces','memory_plates') OR t."IsActive")
                """).ToListAsync(ct);
            var progress = await db.Database.SqlQuery<AssignmentProgress>($"""
                SELECT a.id AS "Id",
                (SELECT count(*)::int FROM assignment_sessions s WHERE s.assignment_id=a.id AND s.student_id={id}) +
                (SELECT count(*)::int FROM memory_assignment_runs r WHERE r.assignment_id=a.id AND r.student_id={id}) AS "AttemptsUsed",
                EXISTS(SELECT 1 FROM assignment_sessions s WHERE s.assignment_id=a.id AND s.student_id={id} AND NOT s.finished AND NOT s.paused AND s.deadline > now()) AS "HasActiveAttempt"
                FROM test_assignments a WHERE a.id = ANY({rows.Select(r => r.Id).ToArray()})
                """).ToListAsync(ct);
            var byId = progress.ToDictionary(p => p.Id);
            return Results.Ok(rows.Select(r => new StudentAssignmentResponse(r.Id, r.TopicId, r.Title, r.GroupId, r.GroupName,
                r.Mode, r.Count, r.Minutes, r.StartsAt, r.EndsAt, r.MaxAttempts, r.IncludeMemory, r.StudentId,
                r.MemoryMinutes, r.PreviewMinutes, byId[r.Id].AttemptsUsed, byId[r.Id].HasActiveAttempt)));
        }).Produces<StudentAssignmentResponse[]>(200).Produces(401).Produces(403);
        student.MapPost("/{id:guid}/start", async (Guid id, HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            if (!http.User.IsInRole("student")) return Results.Forbid();
            var user = User(http);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var rows = await db.Database.SqlQuery<AssignmentRow>($"""
                SELECT a.id AS "Id", a.topic_id AS "TopicId", COALESCE(t."Title", 'Память') AS "Title", a.group_id AS "GroupId", a.student_id AS "StudentId", COALESCE(g.name,recipient."DisplayName") AS "GroupName",
                a.mode AS "Mode", a.question_count AS "Count", a.minutes AS "Minutes", a.starts_at AS "StartsAt",
                a.ends_at AS "EndsAt", a.max_attempts AS "MaxAttempts", a.include_memory AS "IncludeMemory", a.memory_minutes AS "MemoryMinutes", a.preview_minutes AS "PreviewMinutes"
                FROM test_assignments a LEFT JOIN study_groups g ON g.id=a.group_id LEFT JOIN "Users" recipient ON recipient."Id"=a.student_id LEFT JOIN "Topics" t ON t."Id"=a.topic_id
                JOIN "Users" u ON (u."StudyGroupId"=a.group_id OR u."Id"=a.student_id) WHERE a.id={id} AND u."Id"={user} AND (a.mode IN ('memory','memory_faces','memory_plates') OR t."IsActive") FOR UPDATE OF a
                """).ToListAsync(ct);
            if (rows.Count == 0) return Results.NotFound();
            var a = rows[0]; var now = DateTimeOffset.UtcNow;
            if (a.StartsAt > now || a.EndsAt <= now) return Results.Conflict(new { message = "Назначение сейчас недоступно." });
            if ((a.IncludeMemory || a.Mode is "extended" or "memory" or "memory_faces" or "memory_plates") && !await MemorySettings.Enabled(db, ct))
                return Results.Conflict(new { message = "Тест «Память» выключен." });
            StartAssignmentRequest? options = null;
            if (http.Request.ContentLength > 0 || http.Request.Headers.ContainsKey("Transfer-Encoding"))
            {
                try { options = await http.Request.ReadFromJsonAsync<StartAssignmentRequest>(ct); }
                catch (JsonException) { return Results.BadRequest(new { message = "Некорректные параметры запуска." }); }
                catch (InvalidOperationException) { return Results.BadRequest(new { message = "Ожидается JSON." }); }
            }
            if (options?.Count is <= 0) return Results.BadRequest(new { message = "Количество вопросов должно быть положительным." });
            if (a.Mode is "memory" or "memory_faces" or "memory_plates")
            {
                var runs = await db.Database.SqlQuery<Guid>($"""
                    SELECT id AS "Value" FROM memory_assignment_runs WHERE assignment_id={id} AND student_id={user}
                    """).ToListAsync(ct);
                if (a.MaxAttempts > 0 && runs.Count >= a.MaxAttempts) return Results.Conflict(new { message = "Лимит попыток исчерпан." });
                var run = Guid.NewGuid();
                var memoryDeadline = now.AddMinutes(a.Minutes + a.PreviewMinutes);
                if (a.EndsAt.HasValue && a.EndsAt < memoryDeadline) memoryDeadline = a.EndsAt.Value;
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO memory_assignment_runs(id,assignment_id,student_id,deadline,started_at) VALUES ({run},{id},{user},{memoryDeadline},{now})", ct);
                await tx.CommitAsync(ct);
                return Results.Ok(new MemoryStartResponse(true, a.Mode, run, memoryDeadline));
            }
            var existing = await db.Database.SqlQuery<AssignmentSession>($"""
                SELECT id AS "Id", assignment_id AS "AssignmentId", student_id AS "StudentId", deadline AS "Deadline",
                answers AS "Answers", paused AS "Paused", finished AS "Finished", consumed AS "Consumed"
                FROM assignment_sessions WHERE assignment_id={id} AND student_id={user} ORDER BY deadline DESC
                """).ToListAsync(ct);
            var active = existing.FirstOrDefault(x => !x.Finished);
            if (active is not null)
            {
                if (active.Paused) return Results.Conflict(new { message = "Попросите преподавателя разрешить продолжение." });
                if (active.Deadline > now)
                    return await SecureQuiz.ResumeAssigned(db, active.Id, active.Answers, active.Deadline, ct);

                // An expired session uses an attempt and must not block a new one.
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE assignment_sessions SET finished=true, consumed=true WHERE id={active.Id} AND student_id={user}", ct);
            }
            if (a.MaxAttempts > 0 && existing.Count >= a.MaxAttempts)
            {
                await tx.CommitAsync(ct);
                return Results.Conflict(new { message = "Лимит попыток исчерпан." });
            }
            if (options?.Count is int requested && requested > await db.Questions.CountAsync(q => q.TopicId == a.TopicId, ct))
                return Results.BadRequest(new { message = "Количество превышает число вопросов в теме." });
            var session = await SecureQuiz.CreateAssigned(db, a.TopicId, user, options?.Count ?? a.Count, ct);
            if (session is null) return Results.BadRequest(new { message = "В тесте нет вопросов." });
            var deadline = now.AddMinutes(a.Minutes).AddMinutes(a.IncludeMemory ? a.PreviewMinutes + a.MemoryMinutes : 0);
            if (a.EndsAt.HasValue && a.EndsAt < deadline) deadline = a.EndsAt.Value;
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO assignment_sessions(id,assignment_id,student_id,deadline) VALUES ({session.Value},{id},{user},{deadline})", ct);
            await tx.CommitAsync(ct);
            return await SecureQuiz.ResumeAssigned(db, session.Value, "[]", deadline, ct);
        }).Accepts<StartAssignmentRequest>("application/json").Produces<AssignedQuizResponse>(200).Produces<MemoryStartResponse>(200).Produces(400).Produces(401).Produces(403).Produces(404).Produces(409);
        student.MapPost("/memory/{run:guid}/finish", async (Guid run, MemoryAssignmentResult result, HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            if (!http.User.IsInRole("student")) return Results.Forbid();
            if (result.FacesCorrect is < 0 or > 5 || result.PlatesCorrect is < 0 or > 5) return Results.BadRequest();
            var user = User(http);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.Database.SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM memory_assignment_runs WHERE id={run} AND student_id={user} FOR UPDATE
                """).ToListAsync(ct);
            var previous = await db.Attempts.AsNoTracking().SingleOrDefaultAsync(x => x.StudentId == user && x.ClientAttemptId == run, ct);
            if (previous is not null)
            {
                if (previous.MemoryFacesCorrect != result.FacesCorrect || previous.MemoryPlatesCorrect != result.PlatesCorrect)
                    return Results.Conflict(new { message = "Результат уже сохранён с другими ответами." });
                return Results.Ok(AttemptsEndpoints.ToAttemptDto(previous, await AttemptScoring.Scale(db, ct)));
            }
            var modes = await db.Database.SqlQuery<string>($"""
                SELECT a.mode AS "Value" FROM memory_assignment_runs r JOIN test_assignments a ON a.id=r.assignment_id
                WHERE r.id={run} AND r.student_id={user}
                """).ToListAsync(ct);
            if (modes.Count == 0) return Results.NotFound();
            var mode = modes[0];
            if ((mode != "memory_plates") != result.FacesCorrect.HasValue ||
                (mode != "memory_faces") != result.PlatesCorrect.HasValue) return Results.BadRequest();
            var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE memory_assignment_runs SET finished=true WHERE id={run} AND student_id={user} AND NOT finished AND deadline > now()
                """, ct);
            if (changed == 0) return Results.Conflict(new { message = "Попытка завершена или время истекло." });
            var started = await db.Database.SqlQuery<DateTimeOffset>($"""
                SELECT COALESCE(r.started_at, deadline - (a.minutes * interval '1 minute')) AS "Value"
                FROM memory_assignment_runs r JOIN test_assignments a ON a.id=r.assignment_id
                WHERE r.id={run} AND r.student_id={user}
                """).SingleAsync(ct);
            var attempt = new Attempt { StudentId = user, AttemptType = mode, IncludesMemory = true, StartedAt = started, ClientAttemptId = run, TotalQuestions = mode == "memory" ? 10 : 5,
                CorrectAnswers = (result.FacesCorrect ?? 0) + (result.PlatesCorrect ?? 0), FeedbackMode = "end",
                CompletedAt = DateTimeOffset.UtcNow, MemoryFacesCorrect = result.FacesCorrect, MemoryPlatesCorrect = result.PlatesCorrect };
            db.Attempts.Add(attempt);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(AttemptsEndpoints.ToAttemptDto(attempt, await AttemptScoring.Scale(db, ct)));
        });
        student.MapPut("/sessions/{id:guid}/checkpoint", async (Guid id, CheckpointRequest request, HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            if (!http.User.IsInRole("student")) return Results.Forbid();
            var user = User(http);
            if (request.Answers is null) return Results.BadRequest();
            var valid = await db.Database.SqlQuery<bool>($"""
                SELECT EXISTS(SELECT 1 FROM secure_quiz_sessions WHERE id={id} AND student_id={user}
                AND jsonb_array_length(payload::jsonb) >= {request.Answers.Count}) AS "Value"
                """).SingleAsync(ct);
            if (!valid) return Results.BadRequest();
            var n = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE assignment_sessions SET answers={JsonSerializer.Serialize(request.Answers, Json)}
                WHERE id={id} AND student_id={user} AND NOT paused AND NOT finished AND deadline > now()
                """, ct);
            return n == 0 ? Results.Conflict() : Results.NoContent();
        });
    }
}
