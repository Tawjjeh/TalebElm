# Feature Specification: Module Practice Problems & External Verification

> **Status discipline:** The `ModuleProblem`, `UserExternalAccount`, and `UserProblemCompletion` entities, their EF Core configurations/migrations, `IUserExternalAccountRepository`, `ICodeforcesChallengeService` (challenge generation and handle ownership verification), `ExternalAccountResponse`, the `ICodeforcesClient` contract and its Infrastructure HTTP implementation, the learner read endpoint `GET /api/modules/{moduleId}/problems` with `IModuleProblemService` and `ModuleProblemResponse`, and the `AdminOnly` authoring service and endpoints for `ModuleProblem` (`/api/admin/modules/{moduleId}/problems`, `/api/admin/problems/{problemId}`) are **Implemented**. Solve verification, `UserProblemCompletion` writes, and verification endpoints remain **Target** (Phase 3).
> Adheres strictly to the **Zero Manual Gating** principle: all verification is executed automatically by the server.
> External API rules are marked **"Verify against official docs (codeforces.com/apiHelp)"**.

---

## 1. Scope & Objective

To transition learners from passive concept absorption to job-ready engineering proficiency, every Module features practical exercises alongside its exam:

- **Problem Kinds (`ProblemKind` Enum):**
  1. `CodeforcesProblem`: Algorithmic problems on Codeforces for fundamentals modules (`Target`).
  2. `GitHubTask`: CodeCrafters-style automated repository tasks for framework modules (`Target`, detailed in [`10-automated-task-verification.md`](10-automated-task-verification.md)).
- **Zero Manual Gating:** Neither instructors nor admins manually grade or unlock practice problems. Codeforces solves are verified via public APIs, and framework tasks are verified via automated GitHub Actions and SHA integrity checks.
- **Codeforces Profile Token Verification:** Handle ownership is verified without third-party passwords. The server generates a random 128-bit single-use token (expires in 15 minutes) that the learner temporarily places in a profile field (such as `firstName` or `organization`) returned by the public `user.info` method. The platform reads the profile and verifies ownership.
- **Automated Solve Verification:** The platform queries `user.status` to confirm an `OK` verdict matching `contestId` and problem `index`. All-time accepted solves count (including solves completed before platform registration).
- **Dual-Gated Sticky Progression:** A Module unlocks its successor only when **both** hold:
  1. The Module Exam is passed (`PassedExam = true`), if the Module has an exam.
  2. Every problem marked `IsRequired` is completed (`CompletedRequiredProblems = true`), if the Module has problems.
  - If a Module has only an exam, only the exam is required. If a Module has only problems, only problems are required. If it has neither, progression follows the explicit admin-unlock rule. Optional problems are bonus and never block.
  - Both `PassedExam` and problem completion are sticky once achieved.
- **Difficulty Calibration:** Each `ModuleProblem` caches the Codeforces problem rating. In the first Module of a Track, problems must be rated 800 or lower, rising gradually in later modules. This is an authoring guideline and a soft validator warning, not a hard block.

---

## 2. Database & Domain Contract

### 2.1 Entity: UserExternalAccount (Implemented Entity and Mapping)

Stores a learner's linked profile on an external platform and tracks its ownership verification status.

| Field | Type | Nullable | Constraints / Notes | Status |
|---|---|---|---|---|
| `Id` | `Guid` | No | PK, inherited from `BaseEntity` | Implemented |
| `CreatedAt` | `DateTimeOffset` | No | Inherited from `BaseEntity`, UTC | Implemented |
| `UserId` | `Guid` | No | Required FK to `User.Id`. Delete behavior: `Restrict`. | Implemented |
| `Platform` | `ExternalPlatform` | No | Enum: `Codeforces = 1`, `GitHub = 2`. `UNIQUE(UserId, Platform)`. | Implemented |
| `Handle` | `string` | No | Platform username / handle. Application validation (shared Codeforces rule): **3–24** characters from `[A-Za-z0-9_.-]`, trimmed before validation. Column max length is still **64** and non-blank (`CK_UserExternalAccounts_Handle_NotEmpty`); narrowing the column needs a migration. Filtered `UNIQUE(Platform, Handle)` for verified accounts (`Status = 1`). | Implemented |
| `ExternalNumericId` | `string?` | Yes | Numeric user id (used by GitHub). Max length **64**. Filtered `UNIQUE(Platform, ExternalNumericId)` where not null. | Implemented |
| `Status` | `AccountVerificationStatus` | No | Enum: `Pending = 0`, `Verified = 1`, `Expired = 2`. | Implemented |
| `VerificationToken` | `string?` | Yes | Cryptographically random single-use token (≥128 bits hex string). Max length **64**. | Implemented |
| `TokenExpiresAtUtc` | `DateTime?` | Yes | 15 minutes from generation. | Implemented |
| `VerifiedAtUtc` | `DateTime?` | Yes | Timestamp when ownership was successfully verified. | Implemented |

### 2.2 Entity: ModuleProblem (Implemented)

Defines an assigned practice problem associated with a Module.

| Field | Type | Nullable | Constraints / Notes | Status |
|---|---|---|---|---|
| `Id` | `Guid` | No | PK, inherited from `BaseEntity` | Implemented |
| `CreatedAt` | `DateTimeOffset` | No | Inherited from `BaseEntity`, UTC | Implemented |
| `ModuleId` | `Guid` | No | Required FK to `Module.Id`. Delete behavior: `Restrict`. | Implemented |
| `Kind` | `ProblemKind` | No | Enum: `CodeforcesProblem = 1`, `GitHubTask = 2`. | Implemented |
| `ExternalIdentifier` | `string` | No | Problem identifier (e.g., `4A`, `158B` on Codeforces; task slug for GitHub). Max length **100**. | Implemented |
| `Title` | `string` | No | Display title (e.g., "Watermelon - Basic Conditionals"). Max length **150**. | Implemented |
| `GitHubTaskId` | `Guid?` | Yes | Required for `GitHubTask` problems and forbidden for `CodeforcesProblem`; `Restrict` FK. | Implemented |
| `Order` | `int` | No | Display order within Module (1, 2, 3...). `UNIQUE(ModuleId, Order)`. | Implemented |
| `IsRequired` | `bool` | No | If `true`, must be completed to unlock the next module. If `false`, optional bonus. Default `true`. | Implemented |
| `Rating` | `int?` | Yes | Cached Codeforces rating (e.g., 800, 1000). Soft validation warning if Module 1 problem has rating > 800. | Implemented |

> **Target (Decision 42):** authoring validates `GitHubTaskId` by existence through `IUnitOfWork.GitHubTasks.GetByIdAsync` and does not consult `GitHubTask.IsActive`. Retirement is expressed through `TaskVersionStatus` (Decision 35).

### 2.3 Entity: UserProblemCompletion (Unified Model)

The database requires matching `UserProgress(UserId, ModuleId)`. `ModuleId` is derived from the assigned `ModuleProblem`. Previously accepted Codeforces submissions remain eligible when verification records a completion after Module progress exists.

Records that a learner has verified completion of a specific `ModuleProblem`.

| Field | Type | Nullable | Constraints / Notes | Status |
|---|---|---|---|---|
| `Id` | `Guid` | No | PK, inherited from `BaseEntity` | Target |
| `CreatedAt` | `DateTimeOffset` | No | Inherited from `BaseEntity`, UTC | Target |
| `UserId` | `Guid` | No | Required FK to `User.Id`. Delete behavior: `Restrict`. | Target |
| `ModuleProblemId` | `Guid` | No | Required FK to `ModuleProblem.Id`. Delete behavior: `Restrict`. `UNIQUE(UserId, ModuleProblemId)`. | Target |
| `CompletedAt` | `DateTimeOffset` | No | Timestamp of completion verification. | Target |
| `ExternalSubmissionId` | `string?` | Yes | Codeforces submission ID or GitHub repository name. | Target |
| `VerifiedHeadCommitSha` | `string?` | Yes | For GitHub tasks: verified Git commit SHA. | Target |
| `TaskVersionId` | `Guid?` | Yes | For GitHub tasks: FK to `TaskVersion.Id`. | Target |

---

## 3. Workflows & Verification Algorithms

### 3.1 Codeforces Handle Verification Flow

```mermaid
sequenceDiagram
    autonumber
    actor Learner
    participant Platform as TalebElm Platform
    participant CF as Codeforces Public API

    Learner->>Platform: POST /api/users/me/external-accounts (Platform=Codeforces, Handle="tourist")
    Platform->>Platform: Generate 128-bit VerificationToken (15m expiry)
    Platform-->>Learner: 201 Created (Token + Instructions: "Paste token into your Codeforces profile 'First Name' or 'Organization'")
    Learner->>CF: Update Codeforces Profile (First Name = VerificationToken)
    Learner->>Platform: POST /api/users/me/external-accounts/{id}/verify
    Platform->>CF: GET /api/user.info?handles=tourist
    CF-->>Platform: User JSON (firstName, organization, etc.)
    Platform->>Platform: Check if firstName or organization contains VerificationToken
    alt Token Matches & Not Expired
        Platform->>Platform: Set VerificationStatus = Verified, record VerifiedAt, clear VerificationToken
        Platform-->>Learner: 200 OK (Account Verified! You may remove the token from your profile)
    else Token Mismatch or Expired
        Platform-->>Learner: 400 Bad Request (Token not found in profile or expired)
    end
```

> **API Verification Reference:**
> Verify against official docs (`codeforces.com/apiHelp`).
> Method: `user.info`. Parameters: `handles`.
> Inspected fields: `result[0].firstName`, `result[0].organization`.

### 3.2 Codeforces Problem Solve Verification Flow

1. Learner visits an unlocked Module, views assigned Codeforces problems, and submits code directly on Codeforces.
2. Learner clicks **"Verify My Solves"** on TalebElm (`POST /api/modules/{moduleId}/problems/verify`).
3. Platform checks rate limit: enforced per-user cooldown of **60 seconds**. If called within 60s, return `429 Too Many Requests`.
4. Platform calls `ICodeforcesClient.GetUserSubmissionsAsync(handle, from: 1, count: 50)` and pages until it has the submissions it needs; a page smaller than `count` marks the end.
5. If Codeforces API is down or throttled, return `503 Service Unavailable` with `"External verification service is temporarily unavailable"`. Alter **zero** learner state.
6. For each required `ModuleProblem` of kind `CodeforcesProblem`:
   - Match by `contestId` and problem `index` (parsed from `ExternalId`).
   - Check if any submission has `verdict == "OK"`.
   - All-time accepted solves count (including solves submitted prior to TalebElm registration).
7. For each matched problem not yet marked complete:
   - Insert `UserProblemCompletion` record.
8. **Dual-Gated Unlock Evaluation (Atomic):**
   - Check if all `IsRequired` problems for the Module are now completed.
   - Check if the Module Exam is passed (or if the Module has no Exam).
   - If both conditions are satisfied, set the next Module's progress `IsUnlocked = true`.
   - Commit all changes inside a single `UnitOfWork` transaction.

---

## 4. Application Contracts

### 4.1 DTOs (`ExternalAccountResponse`, `ModuleProblemResponse` Implemented; others Target)

```csharp
public record LinkCodeforcesAccountRequest(
    string Handle);

public record ExternalAccountResponse(
    Guid Id,
    int Platform,
    string Handle,
    int VerificationStatus,
    string? VerificationToken,
    DateTimeOffset? TokenExpiresAt,
    DateTimeOffset? VerifiedAt);

public record ModuleProblemResponse(
    Guid Id,
    string Title,
    ProblemKind Kind,
    string ExternalIdentifier,
    int? Rating,
    int Order,
    bool IsRequired,
    bool IsCompleted);

public record VerifySolvesResponse(
    int TotalRequired,
    int TotalCompleted,
    bool AllRequiredCompleted,
    IReadOnlyList<ModuleProblemResponse> Problems,
    bool ModuleUnlocked);
```

### 4.2 Service Interfaces (`IModuleProblemService.GetForLearnerAsync` Implemented; others Target)

```csharp
public interface IProblemVerifier
{
    // No `Kind` here: verifier selection lives in IProblemVerifierFactory.
    Task<VerificationOutcome> VerifyAsync(Guid userId, Guid moduleProblemId, CancellationToken ct = default);
}

public interface IProblemVerifierFactory
{
    IProblemVerifier GetFor(ProblemKind kind);
}

public interface ICodeforcesClient
{
    // null only when Codeforces says the handle does not exist; outages throw
    // ExternalServiceUnavailableException (503) so a failure never looks like "not found".
    Task<CodeforcesUser?> GetUserProfileAsync(string handle, CancellationToken cancellationToken = default);

    // One page from user.status, newest first. Callers page with from/count for all-time checks.
    Task<IReadOnlyList<CodeforcesSubmission>> GetUserSubmissionsAsync(
        string handle,
        int from,
        int count,
        CancellationToken cancellationToken = default);
}

public interface IModuleProblemService
{
    Task<IReadOnlyList<ModuleProblemResponse>> GetForLearnerAsync(Guid userId, Guid moduleId, CancellationToken ct = default);
    Task<ExternalAccountResponse> LinkCodeforcesAccountAsync(Guid userId, LinkCodeforcesAccountRequest request);
    Task<ExternalAccountResponse> VerifyCodeforcesHandleAsync(Guid accountId, Guid userId);
    Task<VerifySolvesResponse> VerifyModuleSolvesAsync(Guid moduleId, Guid userId);
}
```

Only `GetForLearnerAsync` is implemented today; the other members remain Target. Verifiers no longer expose a `Kind`. The caller asks `IProblemVerifierFactory.GetFor` for the verifier matching the problem's `ModuleProblem.Kind`.

---

## 5. API Endpoints Contract

| HTTP Method | Route | Access | Request | Response | Status Codes |
|---|---|---|---|---|---|
| `GET` | `/api/modules/{moduleId}/problems` | **Student** | None | `ModuleProblemResponse[]` | `200 OK`, `401 Unauthorized`, `403 Forbidden` (if module locked), `404 Not Found` (unknown module or unpublished Track) |
| `POST` | `/api/users/me/external-accounts/codeforces` | **Student** | `LinkCodeforcesAccountRequest` | `ExternalAccountResponse` | `201 Created`, `400 Bad Request`, `409 Conflict` |
| `POST` | `/api/users/me/external-accounts/{id}/verify` | **Student** | None | `ExternalAccountResponse` | `200 OK`, `400 Bad Request`, `404 Not Found`, `503 Service Unavailable` |
| `POST` | `/api/modules/{moduleId}/problems/verify` | **Student** | None | `VerifySolvesResponse` | `200 OK`, `400 Bad Request`, `403 Forbidden`, `429 Too Many Requests`, `503 Service Unavailable` |
| `GET` | `/api/admin/modules/{moduleId}/problems` | **AdminOnly** | None | `IReadOnlyList<AdminModuleProblemResponse>` | `200 OK`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found` |
| `POST` | `/api/admin/modules/{moduleId}/problems` | **AdminOnly** | `ModuleProblemRequest` | `AdminModuleProblemResponse` | `201 Created`, `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`, `409 Conflict` |
| `PUT` | `/api/admin/problems/{problemId}` | **AdminOnly** | `ModuleProblemRequest` | `AdminModuleProblemResponse` | `200 OK`, `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`, `409 Conflict` |
| `DELETE` | `/api/admin/problems/{problemId}` | **AdminOnly** | None | None | `204 No Content`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`, `409 Conflict` |
---

## 6. Acceptance Criteria

- [ ] A learner links a Codeforces handle; platform returns a 128-bit single-use token expiring in 15 minutes.
- [ ] Profile verification reads `user.info` via `ICodeforcesClient`; matching `firstName` or `organization` successfully verifies the account.
- [ ] A verified handle cannot be claimed by another user (`409 Conflict`).
- [ ] Solve verification matches Codeforces submissions where `verdict == "OK"` by `contestId` and `index`.
- [ ] Solve verification enforces a 60-second per-user cooldown returning `429 Too Many Requests`.
- [ ] External API downtime returns `503 Service Unavailable` with zero alteration of learner state.
- [ ] Completing all required problems triggers module unlock in the same transaction if the exam was already passed.
- [ ] Zero manual human review or checklist intervention is required at any step.

## Decision 33 and 34 update
One row per `(UserId, Platform)`. Filtered unique indexes apply to verified handles. `CompletedRequiredProblems` on `UserProgress` is sticky. `user.status` paging stops when every required problem is matched, and per-handle caching lasts 60 seconds.
