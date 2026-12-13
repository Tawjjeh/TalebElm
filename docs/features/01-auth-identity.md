# Feature Specification: Auth & User Identity

## 1. MVP Scope & Objective

Create a student account and identify the student on later requests. The `User` model, `UserRole`, password hashing (PBKDF2 via ASP.NET Core Identity), repository, and unique email index exist. Login and register request DTOs/validators, JWT bearer validation, the named authorization policies, and bounded login-endpoint throttling are wired in the API; credential validation, registration, login, and token issuance are not implemented.
Create a student account and identify the student on later requests. The `User` model, `UserRole`, password hashing (PBKDF2 via ASP.NET Core Identity), repository, unique email index, JWT bearer validation, named `StudentOnly`/`AdminOnly` policies, and registration/login (`POST /api/auth/register`, `POST /api/auth/login`) with JWT access-token issuance are implemented.

## 2. Database & Domain Contract (Owned by DB/Domain Team)

### Entities & Fields

| Entity | Field | Type | Nullable | Constraints |
|---|---|---|---|---|
| User | Id | `Guid` | No | PK, inherited from `BaseEntity`, auto-generated |
| User | CreatedAt | `DateTimeOffset` | No | Inherited from `BaseEntity`, initialized to UTC |
| User | Name | `string` | No | Initialized to `string.Empty`; required, max 100, non-blank check |
| User | Email | `string` | No | Initialized to `string.Empty`; required, max 256, unique `NOCASE` index, non-blank check |
| User | PasswordHash | `string` | No | Required, non-blank check; PBKDF2 hash produced by `IPasswordHasher`, never a raw password |
| User | Role | `UserRole` | No | Defaults to `Student` (1); values `Student`/`Instructor`/`Admin` |
| User | JoinedAt | `DateTime` | No | No database default configured; registration sets server UTC |

`CreatedAt` is the technical row-creation timestamp inherited from `BaseEntity`. `JoinedAt` is the business timestamp for when the student joined the platform; it may match `CreatedAt` for self-registration, but it remains a separate field so imports or backfilled accounts can preserve the actual join date.

`PasswordHash` is required and stores a PBKDF2 hash; a raw password must never be stored, logged, or returned. `Role` is the `UserRole` enum (`Student = 1`, `Instructor = 2`, `Admin = 3`).

### Relationships

- `User` has a `TrackEnrollments` collection; each `TrackEnrollment` has a required `User` FK with `Restrict` delete behavior.
- `UserProgress.UserId` has a required FK to `User.Id` with `Restrict` delete behavior, plus a `UserProgress.User` navigation.

### Repository Interface

```csharp
public interface IUserRepository : IRepository<User>
{
    Task<(IReadOnlyList<User> Items, int TotalCount)> GetPagedAsync(int page, int pageSize, CancellationToken ct = default);
    Task<bool> ExistsByEmailAsync(string normalizedEmail, Guid? excludeId = null, CancellationToken ct = default);
    void Remove(User entity);
    Task<User?> GetByEmailAsync(string email, CancellationToken ct = default);
}
```

## 3. Application Contracts (Shared / Joint Ownership)

### DTOs

| DTO | Type | Fields |
|---|---|---|
| `RegisterRequestDTO` | Input | `string Name`, `string Email`, `string Password` |
| `LoginRequestDTO` | Input | `string Email`, `string Password` |
| `AuthTokenResponse` | Output | `string Token`, `DateTimeOffset ExpiresAt`, `UserResponse User` |
| `AdminCreateUserRequest` | Input | `string Name`, `string Email`, `string Password`, `int Role` |
| `UpdateUserRequest` | Input | `string Name`, `string Email`, `int Role` |
| `CreateUserRequest` | Input | `string Name`, `string Email`; no HTTP route uses it |
| `UserResponse` | Output | `Guid Id`, `string Name`, `string Email` |
| `UserProfileResponse` | Output | `Guid Id`, `string Name`, `string Email`, `int Role`, `DateTime JoinedAt` |

> Login and register request DTOs and validators exist. A token-response DTO and an authentication service do not exist yet.
No response DTO carries a password or `PasswordHash`.

### Authentication contracts

- Wire the existing `RegisterRequestDTO` into the registration endpoint.
- Wire the existing `LoginRequestDTO` into the login endpoint; the email/password validator already exists.
- `IAuthService.RegisterAsync` trims the name, trims and lowercases the email, rejects a duplicate email with `409`, stores a PBKDF2 hash, and always assigns `Student`.
- `IAuthService.LoginAsync` returns the same `401` for an unknown email and a wrong password. An unknown email is still checked against a throwaway hash, so response time does not reveal whether the account exists.
- `IJwtTokenGenerator` signs the access token from `JwtOptions`, with the user id, role, and email as claims. There is no refresh token in the MVP (Decision 1).

### Password policy (Decided, MVP)

Passwords are never stored or returned in plain text. Registration enforces the
following complexity rules before hashing (see [OPEN_DECISIONS.md](../OPEN_DECISIONS.md)):

| Rule | Requirement |
|---|---|
| Minimum length | 8 characters |
| Maximum length | 128 characters (protects hashing cost) |
| Character mix | At least one letter and at least one digit |
| Buffer | Reject leading/trailing whitespace-only passwords |
| Storage | Hash with a salted, slow algorithm (e.g. ASP.NET Core `PasswordHasher<T>`); never return the hash |

These values are Decided (MVP) in Decision 14; keep the validator and the hash parameters in sync.

### Role model and authorization policies

Three roles are defined in `UserRole`: `Student` (default after self-registration), `Instructor` (reserved, no distinct MVP permissions) and `Admin` (content author/operator). `Student` and `Admin` are active in the MVP. "Learner" is an aggregate product term, not a stored role — see [`business/BUSINESS_RULES.md`](../business/BUSINESS_RULES.md#role-taxonomy-decision-d-1). Roles are surfaced
as role claims in the issued token. Authorization is enforced with named
policies, not ad-hoc checks in controllers:

| Policy | Roles allowed | Applies to |
|---|---|---|
| `StudentOnly` | `Student`, `Admin` | `GET /api/tracks`, `GET /api/tracks/{id}`, enrollment, lesson reads, exams, `/api/progress/me*` |
| `AdminOnly` | `Admin` | `POST/PUT/DELETE` on Tracks, Modules, Lessons, Exams, and `GET /api/users` |

#### Admin Account Provisioning (MVP)
Self-registration (`POST /api/auth/register`) only creates accounts with the default `Student` role. The first `Admin` account cannot be self-registered via public endpoints; it is provisioned through database seeding or initial startup scripts (`DbInitializer`/manual database insert with a pre-hashed password).

Critical user-management operations (`PUT /api/users/{id}`,
`DELETE /api/users/{id}`) must be `AdminOnly`. A student may read and update
only their own profile; any attempt to modify another user must return `403`.

### Service Interface

```csharp
public interface IUserService
{
    Task<IReadOnlyList<UserResponse>> GetAllAsync(CancellationToken ct = default);
    Task<UserResponse> CreateAsync(CreateUserRequest request, CancellationToken ct = default);
    Task<UserProfileResponse> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<PagedResult<UserProfileResponse>> GetPagedAsync(int page = 1, int pageSize = 20, CancellationToken ct = default);
    Task<UserProfileResponse> AdminCreateAsync(AdminCreateUserRequest request, CancellationToken ct = default);
    Task<UserProfileResponse> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}

public interface IAuthService
{
    Task<AuthTokenResponse> RegisterAsync(RegisterRequestDTO request, CancellationToken ct = default);
    Task<AuthTokenResponse> LoginAsync(LoginRequestDTO request, CancellationToken ct = default);
}
```

**Implementation status:** `AuthService` and the user-management methods behind `UsersController` are implemented. A route for a student to update their own profile does not exist yet.

## 4. API Endpoints Contract (Owned by API Team)

### Endpoints Table

| HTTP Method | Route | Request DTO | Response DTO | Status Codes |
|---|---|---|---|---|
| `POST` | `/api/auth/register` | `RegisterRequestDTO` | `AuthTokenResponse` | Implemented (`AllowAnonymous`): `201`, `400`, `409` |
| `POST` | `/api/auth/login` | `LoginRequestDTO` | `AuthTokenResponse` | Implemented (`AllowAnonymous`): `200`, `400`, `401`, `413`, `429`; rate-limited per client IP and normalized email with `Retry-After` |
| `GET` | `/api/users/me` | — | `UserProfileResponse` | Implemented (`[Authorize]`): `200`, `401`, `404` |
| `GET` | `/api/users` | `page`, `pageSize` | `PagedResult<UserProfileResponse>` | Implemented (`AdminOnly`): `200`, `400`, `401`, `403` |
| `GET` | `/api/users/{id}` | — | `UserProfileResponse` | Implemented (self or `AdminOnly`): `200`, `401`, `403`, `404` |
| `POST` | `/api/users` | `AdminCreateUserRequest` | `UserProfileResponse` | Implemented (`AdminOnly`): `201`, `400`, `401`, `403`, `409` |
| `PUT` | `/api/users/{id}` | `UpdateUserRequest` | `UserProfileResponse` | Implemented (`AdminOnly`): `200`, `400`, `401`, `403`, `404`, `409` |
| `DELETE` | `/api/users/{id}` | — | — | Implemented (`AdminOnly`): `204`, `401`, `403`, `404`, `409` |

### Authentication and authorization rules

- `POST /api/auth/login` is protected by ASP.NET Core's built-in rate limiter, partitioned by client IP and normalized (trimmed, lowercase) email. The default limit is 5 attempts per 60-second window; rejected requests return `429 Too Many Requests` with `Retry-After`. The limit is endpoint-specific and configured under `LoginRateLimit`, which also caps the parsed request body (`MaxBodyBytes`, default 16 KiB) and email length (`MaxEmailLength`, default 256); oversized bodies return `413 Payload Too Large`. Malformed JSON is treated as an empty email partition rather than failing the request. Credential failures must remain indistinguishable (`401`) once login is implemented; the limiter must not add an account-existence signal.
- Forwarded headers are disabled by default. A deployment behind a reverse proxy must enable `TrustedProxies:Enabled` and list the proxy addresses or networks under `KnownProxies`/`KnownNetworks`; `X-Forwarded-For` is ignored unless the immediate peer is explicitly trusted. Configure `ForwardLimit` to the proxy-chain length. With forwarding disabled, the limiter uses the direct connection address.
- The built-in limiter state is per process. A multi-instance deployment needs sticky routing or a distributed limiter store; the current implementation does not share counters between API instances.
- Password hashing (`IPasswordHasher`/`PasswordHasher`), credential validation, access-token issuance, and JWT bearer validation are implemented. No refresh token in the MVP (Decision 1).
- `GET /api/users/{id}` is a separate read contract from list/create and throws `NotFoundException` when the user does not exist.
- Critical user-management operations such as `PUT /api/users/{id}` and `DELETE /api/users/{id}` are `AdminOnly`. A student cannot update or delete any user.
- Enforcement uses the `StudentOnly` and `AdminOnly` policies defined above. Attribute-level `[Authorize(Policy = "...")]` is preferred over manual role checks so the rule lives in one place.
- Issued tokens carry the role claim that the named policies check.

### Input Validation

- Login and register request validators exist, but the controllers do not bind or execute them yet.
- Email uniqueness and non-blank checks are implemented at the database boundary; the registration/login credential flow is not implemented.
- `RegisterRequestValidator` and `LoginRequestValidator` run inside `AuthService`; a failure returns `400`.
- Email is normalized to lowercase before the uniqueness check. The unique index still rejects a duplicate that races past it, as `409`.
- Passwords must satisfy the password policy above; the raw password must never be logged or returned.
- Credentials never appear in a response DTO.

## 5. Domain Exceptions

| Exception | When Thrown |
|---|---|
| `NotFoundException` | User lookup by ID returns `null` |
| `ValidationException` | Missing/invalid name, email, or password fields |
| `ConflictException` | Duplicate email on registration, admin create, or update |
| `UnauthorizedException` | Unknown email or wrong password on login |

## Related external accounts and problems
External account lifecycle is specified under Decision 33 and Feature 07.
