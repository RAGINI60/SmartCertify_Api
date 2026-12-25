# SmartCertify: Architecture and Feature Guide

SmartCertify is a certification-practice platform. Students browse courses, take timed exams, and upload their own study PDFs, from which AI builds a study roadmap with practice questions. Admins manage courses and the question bank.

This document covers both projects:

| Project | Tech | Location | Local URL |
|---|---|---|---|
| Backend API | .NET 8 Web API, EF Core, SQL Server | `Smar_Certify/` (this folder) | `http://localhost:5261` (Swagger at `/swagger`) |
| Frontend | Angular 21 (standalone components, signals) | `../UI/smartcertify/` | `http://localhost:4200` |

Contents:
1. [How the pieces fit together](#1-how-the-pieces-fit-together)
2. [Backend structure](#2-backend-structure)
3. [Database](#3-database)
4. [API reference](#4-api-reference)
5. [Feature flows](#5-feature-flows): auth, profile, courses, exams, AI roadmap
6. [Cross-cutting concerns](#6-cross-cutting-concerns): errors, validation, rate limits, CORS, caching
7. [Configuration and secrets](#7-configuration-and-secrets)
8. [Frontend structure](#8-frontend-structure)
9. [Running locally](#9-running-locally)
10. [Known gaps and next steps](#10-known-gaps-and-next-steps)

---

## 1. How the pieces fit together

```
 Browser (Angular, :4200)
   │  HTTP + JSON, "Authorization: Bearer <JWT>"
   ▼
 SmartCertify.API (:5261) ── controllers, filters, middleware, background worker
   │
   ├── SmartCertify.Application ── services, DTOs, interfaces, AI clients, business rules
   │        │
   │        └── SmartCertify.Domain ── entity classes only (no dependencies)
   │
   └── SmartCertify.Infrastructure ── EF Core DbContext, repositories, auth, email, PDF export
            │
            ├── SQL Server (database "SmartCertify")
            ├── SMTP (Gmail) for password-reset email
            └── AI provider: Gemini (cloud) or Ollama (local), chosen by config
```

**Dependency direction (Clean Architecture):** API → Application + Infrastructure; Infrastructure → Application; Application → Domain. Application only knows *interfaces* (`IExamRepository`, `IEmbeddingService`, `IRoadmapPdfExporter`…); Infrastructure and the AI clients implement them, and `Program.cs` wires implementations to interfaces.

---

## 2. Backend structure

### 2.1 SmartCertify.Domain: entities
`SmartCertify.Domain/Models/`. Plain classes that EF Core maps to tables.

| Entity | Purpose |
|---|---|
| `User` | Login account. `Id` (Guid), `Username` (the email), `PasswordHash`, `Role` (`Admin`/student), `FullName`, `PhoneNumber`, `ProfilePictureUrl`, refresh-token and password-reset-token fields. |
| `Course` | A certification course: `Title`, `Description`, `CreatedBy`, `CreatedOn`. |
| `Question` / `Choice` | Question bank per course. `DifficultyLevel` (Easy/Medium/Hard), `IsCode` (render as code). Each question has choices; exactly one has `IsCorrect = true`. |
| `Exam` | One attempt by a user at a course: `UserId` (→ `Users`), `CourseId`, `Status`, `StartedOn`, `FinishedOn`. |
| `ExamQuestion` | One question inside an exam: `SelectedChoiceId`, `IsCorrect` (set on submit), `ReviewLater` (flag). |
| `ExamStatus` | Constants: `"In Progress"`, `"Completed"`. |
| `StudyDocument` | An uploaded PDF: owner `UserId`, `FileName`, `PageCount`, `Status`, `StatusMessage`, `RoadmapJson`, `CreatedAt`, `CompletedAt`. |
| `StudyDocumentStatus` | Enum: `Queued = 0`, `Processing = 1`, `Completed = 2`, `Failed = 3`. |
| `DocumentChunk` | A ~350-word piece of a PDF's text: `ChunkIndex`, `PageStart`, `PageEnd`, `Text`, `Embedding` (768 floats stored as bytes). |
| `UserProfile`, `Role`, `UserRole`, `Notification`, `UserNotification`, `UserActivityLog`, `BannerInfo`, `ContactU`, `SmartApp` | Legacy tables from the original database-first schema. Mostly unused by the current app (see [§10](#10-known-gaps-and-next-steps)). |

### 2.2 SmartCertify.Application: business logic
| Area | Files | What it does |
|---|---|---|
| DTOs | `DTOs/*.cs`, `ExamDTO.cs`, `DTOs/StudyMaterialDTOs/StudyMaterialDto.cs` | Request/response shapes. Entities are never returned directly. |
| Validation | `DTOValidations/CreateCourseValidator.cs`, `UpdateCourseValidator.cs` | FluentValidation rules for course DTOs. Other DTOs use DataAnnotations (`[Required]`, `[EmailAddress]`, regexes). |
| Mapping | `ProfileMapping.cs` | AutoMapper profile (entity ↔ DTO). |
| Exceptions | `Exceptions/AppExceptions.cs` | `NotFoundException` (→ 404), `ConflictException` (→ 409), `BadRequestException` (→ 400). Thrown by services, turned into ProblemDetails by `GlobalExceptionHandler`. |
| Courses | `Services/CouseService.cs`, `Interfaces/Courses/*` | CRUD for courses. |
| Questions | `Services/QuestionService.cs`, `Interfaces/IQuestion*.cs` | Question bank CRUD (Admin only). |
| Exams | `ExamService.cs`, `IExamRepository.cs`, `Interfaces/IExamService.cs`, `ExamOptions.cs` | Start/resume, save answers, timer, scoring, results, history. See [§5.4](#54-exams). |
| Study materials | `Services/StudyMaterials/*`, `Services/StudyRoadmapGenerator.cs` | PDF upload, chunking, AI pipeline, roadmap. See [§5.5](#55-ai-study-roadmap-from-a-pdf). |
| AI clients | `GeminiClient.cs`, `Services/StudyMaterials/OllamaClient.cs` | Both implement `IEmbeddingService`, `IChatLlmService`, `IAiHealthService`. |
| Auth / email contracts | `Interfaces/IAuthService.cs`, `IEmailService.cs` | Implemented in Infrastructure. |

Key files in `Services/StudyMaterials/`:

| File | Role |
|---|---|
| `PdfPigTextExtractor.cs` | Reads text per page from a PDF (UglyToad.PdfPig). |
| `TextChunker.cs` | Splits page text into overlapping word chunks (350 words, 50 overlap) and remembers page ranges. |
| `VectorMath.cs` | `ToBytes`/`ToFloats` (store vectors in SQL), `Cosine` similarity, `Rank` (top-K search). |
| `StudyPrompts.cs` | System/user prompts and JSON schemas sent to the LLM. |
| `StudyMaterialService.cs` | Upload, list (cursor paging), get, retry, delete. Called by the controller. |
| `*Options.cs` | Settings classes bound from `appsettings.json`. |

### 2.3 SmartCertify.Infrastructure: data and external services
| File | Role |
|---|---|
| `SmartCertifyContext.cs` (+ `SmartCertifyContext.StudyMaterials.cs`) | EF Core `DbContext`: tables, keys, relationships. The second file is a `partial` holding the study-material mapping. |
| `CourseRepository.cs`, `QuestionRepository.cs`, `ExamRepository.cs`, `StudyDocumentRepository.cs` | Data access per feature. `ExamRepository.FullExam()` loads Course → ExamQuestions → Question → Choices with `AsSplitQuery`. |
| `AuthService.cs` | Register, login, JWT creation, refresh-token rotation, logout (revoke). |
| `SmtpEmailService.cs` | Sends email via SMTP (used for password reset). |
| `QuestPdfRoadmapExporter.cs` | Renders a `RoadmapDto` to a PDF study guide with QuestPDF. |
| `StudyProcessingQueue.cs` | In-memory `Channel<int>` of document IDs waiting for AI processing (singleton). |
| `Migrations/` | EF Core migrations (see [§3.2](#32-migrations)). |

### 2.4 SmartCertify.API: HTTP layer
| File | Role |
|---|---|
| `Program.cs` | Dependency injection, auth, CORS, rate limits, AI provider switch, middleware pipeline, applies migrations at startup. |
| `UserController.cs` | Auth, password reset, profile, profile picture, change password. |
| `CourseController.cs` | Course list/detail (public) and admin CRUD. |
| `QuestionController.cs` | Question bank (Admin only). |
| `ExamController.cs` | Exam flow for logged-in users. |
| `StudyMaterials/StudyMaterialController.cs` | PDF upload, status, roadmap, PDF download, retry, delete, AI health. |
| `BackgroundServices.cs` | `StudyProcessingWorker`: a `BackgroundService` that takes document IDs off the queue and runs the AI pipeline, one at a time. |
| `Filters/ValidationFilter.cs` | Runs any registered FluentValidation validator for action arguments; returns 400 with `[{ propertyName, errorMessage }]`. |
| `Filters/GlobalExceptionHandler.cs` | Converts exceptions into ProblemDetails responses. |
| `wwwroot/uploads/profile-pictures/` | Uploaded avatars, served as static files. |

---

## 3. Database

SQL Server, database `SmartCertify`, connection string `ConnectionStrings:DbContext`.

### 3.1 Main relationships
```
Users (Guid Id)
 ├──< Exams (UserId) ──< ExamQuestions >── Questions ──< Choices
 │       └── Courses (CourseId) ──< Questions
 └──< StudyDocuments (UserId) ──< DocumentChunks   (cascade delete)

Courses.CreatedBy → UserProfile (legacy; see §10)
ExamQuestions.SelectedChoiceId → Choices
```

### 3.2 Migrations
| Migration | Change |
|---|---|
| `20261120062915_InitialCreate` | Baseline of the existing database-first schema. |
| `20261120063013_AddUserProfileFields` | `Users.FullName`, `PhoneNumber`. |
| `20261124114153_AddPasswordResetFields` | `PasswordResetTokenHash`, `PasswordResetTokenExpiry`. |
| `20261206121103_AddStudyMaterials` | `StudyDocuments`, `DocumentChunks`. |
| `20261218121512_AddUserProfilePicture` | `Users.ProfilePictureUrl`. |
| `20261223162512_LinkExamsToUsers` | `Exams.UserId` changed from `int` → `UserProfile` to `Guid` → `Users`. Hand-written SQL (SQL Server can't alter int to uniqueidentifier); refuses to run if `Exams` has rows. |

Migrations are applied automatically on startup (`db.Database.Migrate()` in `Program.cs`). To add one:
```
dotnet ef migrations add <Name> --project SmartCertify.Infrastructure --startup-project SmartCertify.API
```
Stop the running API first, or the build fails on locked files.

---

## 4. API reference

Base URL: `http://localhost:5261/api`. 🔒 = needs a JWT; 👑 = Admin role.

### Users: `/api/User`
| Method | Route | Auth | Rate limit | Purpose |
|---|---|---|---|---|
| POST | `register` | | auth | Create account `{ username, password, fullName, phoneNumber }` |
| POST | `login` | | auth | `{ username, password }` → `{ accessToken, refreshToken }` |
| POST | `refresh-token` | | refresh | `{ userId, refreshToken }` → new token pair |
| POST | `logout` | 🔒 | | Revokes the refresh token. 204 |
| POST | `forgot-password` | | auth | Emails a reset link. Always returns the same message (doesn't reveal if the email exists) |
| POST | `reset-password` | | auth | `{ email, token, newPassword }` |
| GET | `me` | 🔒 | | Current user's profile |
| PUT | `me` | 🔒 | | Update name/phone |
| POST | `profile-picture` | 🔒 | | Multipart image upload → `{ profilePictureUrl }` |
| PUT | `change-password` | 🔒 | auth | `{ currentPassword, newPassword }` |

### Courses: `/api/Course`
| Method | Route | Auth | Purpose |
|---|---|---|---|
| GET | `` | | All courses (response-cached 60 s) |
| GET | `{id}` | | One course |
| POST | `` | 👑 | Create |
| PUT | `{id}` | 👑 | Update |
| PATCH | `{id}` | 👑 | Update description only |
| DELETE | `{id}` | 👑 | Delete |

### Questions: `/api/Question` (whole controller 👑)
GET list, GET `{id}`, POST, PUT `{id}`. Students never call this; they get questions through an exam, without the correct answers.

### Exams: `/api/exams` (whole controller 🔒)
| Method | Route | Body / result |
|---|---|---|
| POST | `` | `{ courseId }` → `ExamSessionDto`. Resumes the user's in-progress exam for that course if there is one |
| GET | `` | `ExamSummaryDto[]`: my history |
| GET | `{examId}` | `ExamSessionDto` (no correct answers) |
| PUT | `{examId}/questions/{examQuestionId}` | `{ selectedChoiceId (null = clear), reviewLater }` → 204 |
| POST | `{examId}/submit` | `ExamResultDto` (scores the exam; calling it twice returns the same result) |
| GET | `{examId}/result` | `ExamResultDto` (400 if still in progress) |

### Study materials: `/api/study-materials` (whole controller 🔒)
| Method | Route | Rate limit | Purpose |
|---|---|---|---|
| GET | `ai-status` | | Is the AI provider reachable and are the models available? |
| POST | `` | ai | Upload PDF (multipart `file`) → `StudyDocumentDto` with `id`, status `Queued` |
| GET | `?cursor=&pageSize=10` | | My documents, newest first → `{ items, nextCursor, hasMore }` |
| GET | `{id}` | | One document; includes `roadmap` once `status` is `Completed` |
| GET | `{id}/roadmap/pdf` | | Download the roadmap as PDF (409 if not ready) |
| POST | `{id}/retry` | ai | Re-queue a failed document (keeps finished embeddings) |
| DELETE | `{id}` | | Delete (400 while Queued/Processing) |

Every endpoint only sees the caller's own data: another user's exam or document returns 404.

---

## 5. Feature flows

### 5.1 Authentication
```
Login ──► POST /User/login ──► AuthService verifies PasswordHasher<User> hash
      ◄── { accessToken (JWT, 15 min), refreshToken (random, 7 days, stored on User) }

Angular stores both in localStorage, and the interceptor adds "Authorization: Bearer <accessToken>"
to every request to environment.apiUrl.

On a 401: interceptor ──► POST /User/refresh-token { userId (from JWT), refreshToken }
           ◄── new pair (old refresh token replaced) ──► retries the original request once.
           Refresh fails ──► tokens cleared, redirect to /login?returnUrl=<page>.
```
- **JWT claims:** `Name` (username/email), `NameIdentifier` (user Guid), `Role`. Signed with HMAC using `AppSettings:Token`; issuer and audience come from `AppSettings`.
- **Concurrent 401s** share a single refresh request (`shareReplay` in the frontend `AuthService`).
- **Logout** calls `POST /User/logout` (revokes the refresh token server-side) and clears local storage.
- **Password reset:** `forgot-password` creates a 256-bit random token, stores only its SHA-256 hash (valid 30 min), and emails `FrontendUrl/reset-password?token=…&email=…`. `reset-password` checks the hash and expiry, sets the new password, and clears the token and refresh token. Changing the password also revokes the refresh token.

### 5.2 Profile
- `GET/PUT /User/me` reads/updates `FullName` and `PhoneNumber`.
- `POST /User/profile-picture` validates the image type and size and saves it as `wwwroot/uploads/profile-pictures/<userId>.<ext>`. The returned URL has `?v=<timestamp>` so browsers don't show a cached old picture.
- The header component shows the user's name and avatar and refreshes when the profile page saves.

### 5.3 Courses
- Public list on `/courses` (frontend), loaded from `GET /api/Course`.
- **Start a Test** goes to `/exam/start/:courseId`. If the user isn't logged in, `authGuard` sends them to login with a `returnUrl`, then straight into the exam.
- Admin CRUD exists in the API, but there is no admin UI yet.

### 5.4 Exams
**Rules (all enforced on the server):**

| Rule | Detail |
|---|---|
| Question selection | Up to `Exams:QuestionsPerExam` (10) random questions from the course |
| Time limit | `questions × SecondsPerQuestion` (90 s), counted from `StartedOn`. The server sends `remainingSeconds`; the browser just counts down |
| Grace period | Answers are still accepted for `GraceSeconds` (30 s) after the deadline, to allow for network delay |
| Auto-submit | Any request after deadline + grace finishes the exam. Error message: "Time is up. Your exam was submitted automatically." |
| Resume | Starting a course with an exam already in progress returns that same exam |
| Answers hidden | `ExamSessionDto` never contains `isCorrect`. Correct answers appear only in `ExamResultDto` after submit |
| Validation | A choice must belong to that question, otherwise 400. Saving after submit returns 400 "This exam has already been submitted." |
| Scoring | `ExamService.Finish` marks each `ExamQuestion.IsCorrect`, sets `Status = Completed` and `FinishedOn = min(now, deadline)`. Passed = score ≥ `PassPercent` (70) |

**Flow:**
```
Courses ─"Start a Test"─► /exam/start/:courseId
   POST /api/exams {courseId} ──► ExamSessionDto (questions, choices, remainingSeconds)
   URL is replaced with /exam/:examId (so refresh resumes)

Exam page
   click a choice / flag ──► PUT /api/exams/{id}/questions/{eqId}  (saved immediately: "Saving… / Saved")
   timer hits 0 or user clicks Submit ──► POST /api/exams/{id}/submit
   ──► /exam/:examId/result ──► GET /api/exams/{id}/result

My Exams (/my-exams) ──► GET /api/exams ──► stats, "Continue" for in-progress, Review/Retake for completed
```

**Mock mode:** with `mockExams: true` in the Angular environment file, `ExamService` uses `exam-mock-api.ts` (12 sample questions, stored in `localStorage`) instead of HTTP. Useful for UI work without the backend. It is `false` in both environment files now.

### 5.5 AI study roadmap from a PDF
**Upload (fast, inside the HTTP request):**
1. `POST /api/study-materials` with a PDF (max `MaxUploadMb` = 20 MB).
2. `PdfPigTextExtractor` reads text per page. Scanned/image-only PDFs are rejected (no text).
3. `TextChunker` splits the text into overlapping chunks, saved as `DocumentChunks` without embeddings.
4. A `StudyDocument` is saved as `Queued`, its ID is put on `StudyProcessingQueue`, and the API returns immediately.

**Processing (slow, in `StudyProcessingWorker`, `StudyRoadmapGenerator.ProcessAsync`):**

| Step | What happens | AI used |
|---|---|---|
| 1. Embeddings | Each chunk without a vector is embedded in batches of 16 and saved after each batch (so a restart resumes) | Embedding model |
| 2. Map: topics | Groups of 6 chunks are sent to the chat model, which extracts topics and objectives | Chat model |
| 3. Reduce: roadmap | All topics are merged into ordered modules with estimated hours | Chat model |
| 4. RAG questions | For each topic (up to `MaxTopicsForQuestions`): embed "topic + objectives", rank chunks by cosine similarity (`VectorMath.Rank`), send the top 4 as context, get `QuestionsPerTopic` grounded questions with source pages | Embedding + chat |
| 5. Emphasis / "frequently asked" | Topic emphasis = number of chunks with similarity ≥ 0.6; the top questions from the most-emphasised topics become `FrequentlyAskedQuestions` | none (local maths) |
| 6. Save | `RoadmapJson` saved, status `Completed`, `StatusMessage = "Roadmap ready."` | — |

- **Progress:** each step updates `StatusMessage` ("Creating embeddings…", "Writing questions (2/4)…"). The frontend polls `GET /{id}` every 4 s.
- **Failure:** status `Failed` with a readable reason (timeout, quota, bad key). `POST /{id}/retry` continues from where it stopped; existing embeddings are reused.
- **On startup:** the worker re-queues every `Queued` or `Processing` document, so a restart doesn't lose work.
- **Output:** a `RoadmapDto` with `title`, `overview`, `modules[] → topics[] → questions[]`, and `frequentlyAskedQuestions[]`. Each question has type (`mcq`/`short`), choices, answer, explanation, difficulty, importance and source pages.
- **Download:** `GET /{id}/roadmap/pdf` renders the stored JSON with QuestPDF; nothing extra is stored.

**AI provider switch (`AiProvider` in config):**

| | Ollama | Gemini |
|---|---|---|
| Where | Local (`http://localhost:11434`) | Google cloud API |
| Chat model | `llama3.1:8b` | `gemini-3.5-flash-lite` (configurable) |
| Embedding model | `nomic-embed-text` (768-d) | `gemini-embedding-001` (768-d) |
| Cost / limits | Free, limited by your machine | Free tier has low daily/minute limits; billing removes them |
| Extras | — | Throttle (`MaxRequestsPerMinute`), retries with Google's `retryDelay` on 429/503, stops immediately when the daily quota is exhausted, `ThinkingLevel` for 3.x models (set to `""` for 2.x) |

Both clients implement the same three interfaces, so nothing else changes. **Embeddings from one provider can't be searched with the other**, so a document that is half-processed when you switch must be re-uploaded or retried with the original provider. Finished roadmaps are plain JSON and are unaffected.

---

## 6. Cross-cutting concerns

| Concern | Implementation |
|---|---|
| **Error format** | `GlobalExceptionHandler` + `AddProblemDetails()`: exceptions become `{ status, title, detail }`. 5xx errors are logged and the detail is replaced with a generic message. `UseStatusCodePages()` gives empty 404/405 responses a ProblemDetails body too. Errors returned directly by controllers (`BadRequest("...")`) are plain strings; the frontend handles both. |
| **Validation** | DataAnnotations on DTOs (automatic 400 from `[ApiController]`), plus FluentValidation via `ValidationFilter` for course DTOs. |
| **Rate limiting** | `auth`: 5/min per IP (login, register, forgot/reset/change password). `refresh`: 20/min per IP. `ai`: 5 per 10 min per user (upload, retry). Rejected requests get 429. |
| **CORS** | Policy `AllowAngular`, origins from `Cors:AllowedOrigins` (default `http://localhost:4200`), credentials allowed, exposes `Content-Disposition` so Angular can read download file names. |
| **HTTPS** | `UseHsts()` + `UseHttpsRedirection()` only outside Development (locally, redirecting would break CORS preflight on `http://localhost:5261`). |
| **Caching** | `AddResponseCaching()` + `[ResponseCache(Duration = 60)]` on the course list (in-memory, per server). Redis/Output Caching is a possible upgrade. |
| **Static files** | `UseStaticFiles()` serves `wwwroot` (profile pictures). |
| **Logging** | Default ASP.NET logging. The AI clients log each retry and its cause. |

Middleware order in `Program.cs`:
`ExceptionHandler → StatusCodePages → (Swagger | HSTS + HTTPS redirect) → CORS → StaticFiles → ResponseCaching → RateLimiter → Authentication → Authorization → Controllers`.

---

## 7. Configuration and secrets

`SmartCertify.API/appsettings.json`:

| Section | Keys | Notes |
|---|---|---|
| `ConnectionStrings:DbContext` | SQL Server connection | Local machine name; override per environment |
| `AppSettings` | `Issuer`, `Audience`, `AccessTokenMinutes` (default 15) | `Token` (signing key) is a **secret** |
| `EmailSettings` | `Host`, `Port`, `Username`, `From` | `Username`, `From` and `Password` are kept in user-secrets (empty in the file) |
| `FrontendUrl` | Base URL used in reset-password emails | |
| `Cors:AllowedOrigins` | Array of frontend URLs | Defaults to localhost:4200 |
| `Exams` | `QuestionsPerExam` 10, `SecondsPerQuestion` 90, `GraceSeconds` 30, `PassPercent` 70 | |
| `StudyMaterials` | `MaxUploadMb`, `ChunkSizeWords`, `ChunkOverlapWords`, `EmbeddingBatchSize`, `ChunksPerTopicExtraction`, `MaxTopicsForQuestions`, `QuestionsPerTopic`, `RetrievalTopK`, `EmphasisSimilarityThreshold`, `FrequentQuestionCount` | Lower `MaxTopicsForQuestions` to save AI calls |
| `AiProvider` | `Gemini` or `Ollama` | |
| `Gemini` | `ChatModel`, `EmbedModel`, `EmbedDimensions`, `Temperature`, `ThinkingLevel`, `RequestTimeoutMinutes`, `MaxRetries`, `MaxRequestsPerMinute` | `ApiKey` is a **secret** |
| `Ollama` | `BaseUrl`, `ChatModel`, `EmbedModel`, `ContextWindow`, `Temperature`, `RequestTimeoutMinutes` | |

**Secrets are never stored in `appsettings.json`.**
- Locally, use user-secrets:
  ```
  dotnet user-secrets set "AppSettings:Token" "<64+ random chars>" --project SmartCertify.API
  dotnet user-secrets set "EmailSettings:Username" "<sender gmail address>" --project SmartCertify.API
  dotnet user-secrets set "EmailSettings:From" "<sender gmail address>" --project SmartCertify.API
  dotnet user-secrets set "EmailSettings:Password" "<smtp app password>" --project SmartCertify.API
  dotnet user-secrets set "Gemini:ApiKey" "<key>" --project SmartCertify.API
  ```
- When deployed, use environment variables with `__` for `:`, e.g. `AppSettings__Token`, `Gemini__ApiKey`.

The app refuses to start if `AppSettings:Token` is missing, or if `AiProvider` is `Gemini` and `Gemini:ApiKey` is missing.

**Frontend:** `src/environments/environment.development.ts` (used by `ng serve`) and `environment.ts` (production build): `apiBase`, `apiUrl`, `mockExams`.

---

## 8. Frontend structure

`../UI/smartcertify/src/app/`

### 8.1 Core
| File | Role |
|---|---|
| `app.config.ts` | Providers: router, `HttpClient` with the interceptor. |
| `app.routes.ts` | All routes and guards (below). |
| `app.ts` / `app.html` | Shell: header, `<router-outlet>`, footer. |
| `services/AuthService.ts` | Session as a signal decoded from the JWT (`id`, `name`, `role`), `isLoggedIn()`, `isAdmin`, login/register/forgot/reset, `refresh()`, `logout(returnUrl?)`. |
| `service/custom-interceptor.ts` | Adds the Bearer token to API calls (not to auth endpoints), refreshes on 401 and retries, redirects to login if refresh fails. |
| `guards/auth.guard.ts` | `authGuard` (must be logged in, keeps `returnUrl`), `adminGuard`, `guestGuard` (logged-in users are sent to `/home`). |

### 8.2 Routes
| Path | Component | Guard |
|---|---|---|
| `''` | redirect to `login` | |
| `login`, `register` | `Login`, `Register` | guest |
| `forgot-password`, `reset-password` | `ForgetPassword`, `ResetPassword` (reads `token` and `email` from query params) | |
| `home`, `courses`, `videos`, `about`, `contact-us` | public pages | |
| `roadmap`, `roadmap/:id` | `RoadmapComponent` | auth |
| `update-profile` | `UpdateProfile` | auth |
| `exam/start/:courseId`, `exam/:examId` | `ExamTake` | auth |
| `exam/:examId/result` | `ExamResultPage` | auth |
| `my-exams` | `MyExams` | auth |
| `**` | `NotFound` | |

### 8.3 Services and models
| Service | Calls |
|---|---|
| `AuthService` | `/User/login`, `register`, `refresh-token`, `logout`, `forgot-password`, `reset-password` |
| `UserService` | `/User/me` (GET/PUT), `profile-picture`, `change-password` |
| `CoursesService` | `/Course` |
| `ExamService` | `/exams/*`, or `exam-mock-api.ts` when `mockExams` is true. Also exports `examErrorMessage()` |
| `RoadmapService` | `/study-materials` upload, `list(cursor, pageSize)`, `get`, `watch` (polls every 4 s until Completed/Failed), `retry`, `delete`, `downloadPdf` |
| `VideoService` | Static in-app video list (no API) |
| `ContactService` | Empty (contact form not wired) |

Models in `models/`: `course.ts`, `exam.ts`, `profile.ts`, `roadmap.ts` (includes `CursorPage<T>`). They mirror the backend DTOs in camelCase.

### 8.4 Pages
| Page | What the user can do |
|---|---|
| **Header** | Nav links; when logged in, "My Exams", "Generate Roadmap" and an avatar dropdown (My profile, My exams, My roadmaps, Logout). |
| **Login / Register** | Validation, error messages, `returnUrl` support, "registered" notice after sign-up. |
| **Forgot / Reset password** | Request link; set new password from the emailed link. |
| **Courses** | List with loading/error states, Start a Test. |
| **Exam (take)** | Timer (orange under 2 min, red under 30 s, auto-submit at 0), question navigator, A–D choice cards, saving indicator, flag for review, clear answer, keyboard shortcuts (← → and A–D), submit confirmation showing how many questions are unanswered. Opens on the first unanswered question when resuming. |
| **Exam result** | Score ring, pass/fail, stats, filter All/Incorrect/Correct, per-question review with your answer and the correct one, retake, print. |
| **My Exams** | Totals (taken, passed, average, best), continue in-progress, completed list with review/retake. |
| **Roadmap** | Upload PDF, live progress bar with status text, "My roadmaps" list (load more, open, delete), roadmap view (frequently-asked questions, modules, topics, objectives, questions with reveal-answer), retry on failure, Download PDF button (disabled-looking spinner until ready). |
| **Update profile** | Edit name/phone, upload picture, change password. |
| **Home, About, Videos, Contact, Not found** | Static/content pages. |

---

## 9. Running locally

**Prerequisites:** .NET 8 SDK, SQL Server, Node + Angular CLI, and either a Gemini API key or Ollama with `llama3.1:8b` and `nomic-embed-text` pulled.

```
# Backend
cd Smar_Certify
dotnet user-secrets set "AppSettings:Token" "..." --project SmartCertify.API   # once
dotnet user-secrets set "Gemini:ApiKey" "..." --project SmartCertify.API       # if AiProvider = Gemini
dotnet run --project SmartCertify.API          # applies migrations, serves http://localhost:5261

# Frontend
cd ../UI/smartcertify
npm install
ng serve                                        # http://localhost:4200
```

**Quick checks:**
- `http://localhost:5261/swagger` loads. Use **Authorize** with a token from `login` to call protected endpoints.
- `GET /api/study-materials/ai-status`: `reachable`, `chatModelInstalled`, `embedModelInstalled` all `true`.
- Courses → Start a Test → answer → Submit → result page.

---

## 10. Known gaps and next steps

| Area | Gap |
|---|---|
| Admin | No admin UI. Three methods still throw `NotImplementedException`: `CouseService.cs:65`, `QuestionService.cs:55` and `QuestionRepository.cs:53` (question/choice editing). `CreateQuestionDto` has no choices. |
| Data model | `Course.CreatedBy` still points at the legacy `UserProfile` table (row id 1), not `Users`. The legacy tables could be removed after that. |
| Exams | `QuestionsPerExam` is 10, but courses currently have at most 5 questions. There is no "explanation" column, so the result page hides its explanation box. Choices are not shuffled. |
| Contact | `ContactService.ts` is empty; the contact form isn't connected to an API. |
| Code tidy-up | `QuestionRepository.cs:17` assigns `mapper = mapper` (field stays null). `IStudyMaterialService` still has the old non-paged `GetDocumentsAsync` overload. Exam files (`ExamService.cs`, `ExamDTO.cs`, `ExamOptions.cs`, `IExamRepository.cs`) sit in the Application project root instead of `Services/`, `DTOs/`, `Interfaces/`. Unused frontend components: `video-scroll`, `data-binding-component`. |
| Deployment | Not a git repository yet. Profile pictures are stored on local disk (use Blob storage when deploying with several instances). Migrations run at startup (better: run them from the deploy pipeline). No Dockerfile, CI or `/health` endpoint. The AI worker runs in the API process, so the host must stay awake (e.g. Azure "Always On"). |
| AI | Free Gemini tier allows only ~20 chat requests/day; use billing or Ollama for regular use. Scanned PDFs need OCR, which isn't supported. |
