# Feature Specification: Exams Management

## 1. MVP Scope & Objective

Attach an exam to a Module and grade the learner's answers against its pass threshold. `ExamQuestion` and `ExamOption` are stored, and `ExamService.SubmitAsync` grades a submission on the server from the stored answer key (Decision 37), then writes `Score` and the sticky `PassedExam` flag to the learner's `UserProgress` row. When `CompletedRequiredProblems` already holds, the same transaction unlocks the next Module in the Track (Decision 32). Wiring the controller and the problem-verified trigger for the gate remain target (#444).

## 2. Database & Domain Contract (Owned by DB/Domain Team)

### Entities & Fields

| Entity | Field | Type | Nullable | Constraints |
|---|---|---|---|---|
| Exam | Id | `Guid` | No | PK, inherited from `BaseEntity` |
| Exam | CreatedAt | `DateTimeOffset` | No | Inherited from `BaseEntity`, UTC |
| Exam | Title | `string` | No | Initialized `string.Empty`; required, max length **150**, non-blank check |
| Exam | PassThreshold | `int` | No | `1–100` in the same `0–100` score scale; enforced by application validation and by the `CK_Exams_PassThreshold_Range` database check. |
| Exam | ModuleId | `Guid` | No | FK → `Module.Id`; `UNIQUE(ModuleId)` — at most one exam per Module (a Module MAY have no Exam) |

### Relationships

- `Exam.ModuleId` → `Module.Id`: one-to-one per Module (at most one Exam per Module), mapped through the `Exam.Module` / `Module.Exam` navigation pair with `DeleteBehavior.Restrict` and `UNIQUE(ModuleId)`.

### Repository Interface

```csharp
public interface IExamRepository : IRepository<Exam> { }
```

### EF Core Notes

- `ExamConfiguration` maps `Exam.Module` one-to-one (`HasOne/WithOne` on `ModuleId`) with `DeleteBehavior.Restrict` and a unique index on `ModuleId`.
- Field rules: `Title` required, max length 150; `PassThreshold` is validated as `1–100` in Application, and the database check `CK_Exams_PassThreshold_Range` enforces the same range.

### Questions and answer keys

No question, option, or answer entity exists. For the MVP, use multiple choice:

| Entity | Field | Type | Nullable | Constraints |
|---|---|---|---|---|
| ExamQuestion | Id | Guid | No | Inherited primary key |
| ExamQuestion | ExamId | Guid | No | FK to Exam |
| ExamQuestion | Prompt | string | No | Required question text |
| ExamQuestion | Order | int | No | Display order within Exam |
| ExamQuestion | Points | int | No | Positive points for a correct answer |
| ExamOption | Id | Guid | No | Inherited primary key |
| ExamOption | ExamQuestionId | Guid | No | FK to ExamQuestion |
| ExamOption | Text | string | No | Learner-visible option text |
| ExamOption | IsCorrect | bool | No | Server-only grading data; never return in learner responses |

Decided (MVP, Decision 7): each question has at least two options and exactly one correct option. Keep these as Application validation until a database constraint is selected.

### Scoring rule (MVP — binding)

- `Score` is an integer `0–100`. `PassThreshold` is an integer `1–100` in the same scale.
- `Score` = sum of `Points` of the questions the learner answered correctly, normalized to the `0–100` scale. An unanswered or wrong question earns 0.
- `Exam.HasPassed(score)` stays `score >= PassThreshold`.
- Grading is server-side only: the Application service compares submitted option IDs against server-side `IsCorrect` values. A client-supplied score is never trusted.
- Only the latest aggregate result is stored in `UserProgress`; attempt history is out of MVP scope.

### Retake policy (MVP — binding)

- **Attempt limit:** unlimited attempts in the MVP.
- **Cooldown:** none in the MVP; a learner may resubmit immediately.
- **Kept result:** the latest score overwrites `UserProgress.Score` (latest-wins), but
  `PassedExam` is sticky and is never reset by a later failure (sticky-wins).
- **Pass permanence:** once a learner passes, later failed retakes change `Score` but leave `PassedExam = true` and leave the unlocked next Module unlocked.
- **When to revisit:** if abuse or load becomes a problem, add a cooldown and/or
  a maximum-attempt rule here and in
  [OPEN_DECISIONS.md](../OPEN_DECISIONS.md) before implementing.
  A cooldown would require storing the last attempt time, which the current
  `UserProgress` entity does not have.

## 3. Application Contracts (Shared / Joint Ownership)

### DTOs

| DTO | Type | Fields |
|---|---|---|
| `CreateExamRequest` | Current input | `Guid ModuleId`, `string Title`, `int PassThreshold`, `IReadOnlyList<CreateExamQuestionRequest> Questions` (nested questions, #273) |
| `UpdateExamRequest` | Current input | `string Title`, `int PassThreshold` |
| `UpdateExamQuestionRequest` | Current input | `string Prompt`, `int Order`, `int Points` |
| `AddExamOptionRequest` | Current input | `string Text`, `bool IsCorrect` |
| `ExamQuestionResponse` | Current output | `Guid Id`, `string Prompt`, `int Order`, `int Points`, `IReadOnlyList<ExamOptionResponse> Options` (learner-safe; never `IsCorrect`) |
| `ExamOptionResponse` | Current output | `Guid Id`, `string Text` (learner-safe; never `IsCorrect`) |
| `SubmitExamAnswersRequest` | Current input | `Guid ExamId`, `IReadOnlyList<SubmittedAnswer> Answers` |
| `SubmittedAnswer` | Current input | `Guid QuestionId`, `Guid OptionId` |
| `ExamResponse` | Current output | `Guid Id`, `string Title`, `int PassThreshold`, `Guid ModuleId` |
| `ExamResultResponse` | Output | `Guid ExamId`, `bool Passed`, `int Score` |

Add nested collections so POST/GET can describe the exam body:

- `CreateExamQuestionRequest`: prompt, order, points, and `CreateExamOptionRequest[] Options`.
- `CreateExamOptionRequest`: option text and correctness flag.
- `ExamQuestionResponse`: id, prompt, order, points, and learner-safe `ExamOptionResponse[] Options`.
- `ExamOptionResponse`: id and option text only; never return `IsCorrect` to the learner.

### Service Interface

```csharp
public interface IExamService
{
    Task<ExamResponse> CreateAsync(CreateExamRequest request);
    Task<ExamResponse> GetByIdAsync(Guid id);
    Task<ExamResultResponse> SubmitAsync(Guid userId, SubmitExamAnswersRequest request, CancellationToken ct = default);
    Task<ExamResponse> UpdateAsync(Guid id, UpdateExamRequest request, CancellationToken ct = default);
    Task<ExamQuestionResponse> UpdateQuestionAsync(Guid examId, Guid questionId, UpdateExamQuestionRequest request, CancellationToken ct = default);
    Task<ExamQuestionResponse> AddOptionAsync(Guid examId, Guid questionId, AddExamOptionRequest request, CancellationToken ct = default);
    Task<ExamQuestionResponse> RemoveOptionAsync(Guid examId, Guid questionId, Guid optionId, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}
```

**Implementation status:** `ExamService.GetByIdAsync` loads an Exam and throws `NotFoundException` when missing. `ExamService.SubmitAsync` validates submitted answers against `Exam.Questions`, grades strictly on the server, updates `UserProgress.Score` (latest wins) and `UserProgress.PassedExam` (sticky), and returns `ExamResultResponse` without `IsCorrect`. `CreateAsync` (#273) persists an exam with nested questions and options in one `SaveChangesAsync` call, with 404 for a missing Module and 409 for a Module that already has an exam. The admin maintenance operations (#285) are implemented: `UpdateAsync` edits `Title`/`PassThreshold`; `UpdateQuestionAsync`, `AddOptionAsync`, and `RemoveOptionAsync` load the exam via `GetWithQuestionsAsync` and re-validate Decision 7 on the question's post-write state (400 on violation); `DeleteAsync` returns 409 when any `UserProgress` row references the exam's `ModuleId` (checked via `IUserProgressRepository.ExistsForModuleAsync`) and otherwise removes the exam with its questions and options (`IExamRepository.RemoveAsync`). The exam path unlocks the next Module when `CompletedRequiredProblems` already holds; the shared gate and the problem-side trigger remain target (#444). `Exam.HasPassed(int score)` implements `score >= PassThreshold`.

### Maintenance rules (binding)

- Changing `PassThreshold` does not alter existing `UserProgress` rows. Scores and `PassedExam` were computed against the threshold in force at submit time and stay as they are; the new threshold applies only to future submissions.
- An exam cannot be deleted while any `UserProgress` row references its `ModuleId`: `DeleteAsync` throws `ConflictException` (409). The exam, its questions, and its options are removed together in one `SaveChangesAsync` call once the guard passes.

## 4. API Endpoints Contract (Owned by API Team)

### Endpoints Table

| HTTP Method | Route | Request DTO | Response DTO | Status Codes |
|---|---|---|---|---|
| `POST` | `/api/exams` | `CreateExamRequest` | `ExamResponse` | `201 Created`, `400 Bad Request` |
| `GET` | `/api/exams/{id}` | — | `ExamResponse` | `200 OK`, `404 Not Found` |
| `POST` | `/api/exams/{id}/submit` | `SubmitExamAnswersRequest` | `ExamResultResponse` | `200 OK`, `400 Bad Request`, `404 Not Found` |
| `PUT` | `/api/exams/{id}` | `UpdateExamRequest` | `ExamResponse` | `200 OK`, `400 Bad Request`, `403 Forbidden`, `404 Not Found` |
| `PUT` | `/api/exams/{examId}/questions/{questionId}` | `UpdateExamQuestionRequest` | `ExamQuestionResponse` | `200 OK`, `400 Bad Request`, `403 Forbidden`, `404 Not Found` |
| `POST` | `/api/exams/{examId}/questions/{questionId}/options` | `AddExamOptionRequest` | `ExamQuestionResponse` | `200 OK`, `400 Bad Request`, `403 Forbidden`, `404 Not Found` |
| `DELETE` | `/api/exams/{examId}/questions/{questionId}/options/{optionId}` | — | `ExamQuestionResponse` | `200 OK`, `400 Bad Request`, `403 Forbidden`, `404 Not Found` |
| `DELETE` | `/api/exams/{id}` | — | — | `204 No Content`, `403 Forbidden`, `404 Not Found`, `409 Conflict` |

> `ExamsController` wires the learner `GET /api/exams/{id}` and `POST /api/exams/{id}/submit` routes plus module-exam lookup, and the five admin maintenance endpoints above are wired to `IExamService` and gated by the `AdminOnly` policy (#285). `POST /api/exams` remains a placeholder throwing domain `NotImplementedException` even though `ExamService.CreateAsync` is implemented.

The target submit request contains selected question/option IDs, not a score. The API takes the learner ID from the authenticated identity and passes it explicitly to Application; it must not come from request JSON. Calculate the score from server-side `IsCorrect` values, store the current Module result, and unlock only the next Module after a pass.

### Input Validation

- `CreateExamRequest`: `Title` must not be empty and must fit 150 characters; `PassThreshold` must be between 1 and 100.
- `CreateExamRequest.Questions` must not be empty. Each question needs at least two options and exactly one correct option.
- `UpdateExamRequest`: same `Title` (non-empty, max 150) and `PassThreshold` (1–100) rules as create.
- `UpdateExamQuestionRequest`: `Prompt` non-empty, `Order >= 1` and unique within the exam, `Points > 0`.
- `AddExamOptionRequest`: `Text` non-empty.
- Question/option writes re-validate Decision 7 on the question's post-write state (`Points > 0`, at least 2 options, exactly 1 `IsCorrect == true`, unique `Order`); violations throw `FluentValidation.ValidationException` (400) and nothing is persisted.
- `SubmitExamAnswersRequest`: requires non-null `Answers` covering every question in the exam exactly once with valid option IDs belonging to each question.
- `CreateExamRequestValidator`, `UpdateExamRequestValidator`, `UpdateExamQuestionRequestValidator`, and `AddExamOptionRequestValidator` exist.

### Submission persistence decision (planned)

- Do not persist per-question learner answers in the MVP.
- Grade the submission in memory from selected option ids and server-side answer keys.
- Persist only the aggregate module outcome already represented by `UserProgress`: latest `Score`, `PassedExam`, and unlocked-next-module effect.
- If review history or analytics become requirements later, add dedicated `ExamAttempt` and `StudentAnswer` entities instead of overloading `UserProgress`.

## 5. Domain Exceptions

| Exception | When Thrown |
|---|---|
| `NotFoundException` | Exam lookup by ID returns `null`; Module referenced by `ModuleId` not found |
| `ValidationException` | `PassThreshold` out of range or `Title` empty (planned wiring) |
| `ConflictException` | Duplicate exam per module (target; currently backed by the unique index) |
| `ConflictException` | Deleting an exam whose `ModuleId` is referenced by any `UserProgress` row |
| `DomainException` | General exam business rule violations |
