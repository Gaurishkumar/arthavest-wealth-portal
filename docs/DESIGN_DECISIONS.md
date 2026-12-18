# System Design Decisions

Format: decision, alternatives, why, cost.

## D-01 Modular monolith
**Alternatives.** Microservices; one unstructured project.
**Why.** One team, one database, related data. Microservices add network failures, distributed transactions and deployment work without a benefit at this size. Separate projects keep boundaries, so a module can be extracted later.
**Cost.** Everything scales together.

## D-02 Four layers with dependencies pointing inward
**Alternatives.** Controllers talking to EF directly; vertical slices.
**Why.** Rules can be tested without infrastructure. AWS adapters are replaceable.
**Cost.** More files for small features.

## D-03 No repository classes, no MediatR, no AutoMapper
**Why.** `DbSet` is already a repository and `DbContext` a unit of work. Plain method calls are easier to follow and debug than a mediator. Hand-written mapping is compile-checked.
**Cost.** `Application` references EF Core. Accepted knowingly; the interface `IAppDbContext` limits it.

## D-04 Business rules inside entities
**Alternatives.** Rules in services with plain data classes ("anemic model").
**Why.** `Status` has a private setter, so no code path can skip the state machine. All transitions are one table in `ApplicationStatusRules`.
**Cost.** EF needs private constructors and backing fields.

## D-05 Short JWT plus rotating refresh token
**Alternatives.** Server sessions; one long JWT; tokens in localStorage.
**Why.** A JWT needs no lookup to identify the caller. 15 minutes limits a stolen one. The refresh token is HttpOnly, so injected scripts cannot read it. Rotation lets theft be *detected*: an already-used token appearing again ends the whole family.
**Details.** Every operation that creates or revokes tokens locks the user row first, so a refresh cannot race a sign-out. A 10-second grace lets two tabs refresh at once. A 30-second cached check closes the gap where a deactivated user's JWT would still work.
**Cost.** More code than sessions.

## D-06 Ownership in the query, 404 instead of 403
`WHERE Id = @id AND CustomerId = @me`. Forgetting a separate check is impossible, and a stranger cannot learn that an id exists.

## D-07 Transactional outbox
**Alternatives.** Send email inside the request; Amazon SQS.
**Why.** Sending inside the request: an email outage would fail an approval, or a rollback would follow an email already sent. With the outbox, the decision and the *intention* to email commit together.
**Why not SQS now.** It needs the outbox anyway to be reliable, and the volume is small. The handlers would not change if SQS were added.
**Details.** Messages are claimed one at a time and emails go first. Quick messages on one ticket share one waiting analysis, and ticket writing is rate limited, so one customer cannot flood the worker or the AI bill.
**Cost.** At-least-once delivery: a crash after sending but before marking can send an email twice.

## D-08 Optimistic concurrency
**Alternatives.** Pessimistic locks; last write wins.
**Why.** Conflicts are rare, people think for minutes, and a lock held that long blocks others. `rowversion` detects the conflict at save time.

## D-09 Constraints in the database as well as in code
Two parallel requests can both pass an `if`. Only the database sees both.

## D-10 Encrypt PAN per column, with a blind index
**Alternatives.** Database-level encryption (TDE) only; plain text.
**Why.** TDE protects stolen disks, not a leaked query result or backup read. Column encryption does.
**Cost.** The column cannot be searched by part. Losing the key loses the data, so it belongs in Secrets Manager.

## D-11 Files through the API, not public or pre-signed links
**Why.** Each download is authorised and audited.
**Cost.** Bytes pass through our server. At 5 MB per file this is fine.

## D-12 File type from content
Extension and Content-Type come from the sender. The first bytes must match an allowed type **and** agree with the extension. Names shown are sanitised; storage keys are random.

## D-13 AI behind one interface with a fallback
`ITicketAssistant` has two implementations, and a decorator adds timeout and fallback.
**Alternatives.** Calling the model directly from the controller.
**Why.** Support must work when the AI does not, and tests must run without cost. The UI always names the provider and says when a fallback answered.

## D-14 One AI call that returns all four results
**Alternatives.** Four calls.
**Why.** One call is cheaper and consistent: the reply fits the sentiment it was written for. Structured output (JSON Schema) makes the answer parseable. Anything invalid is treated as failure.

## D-15 AI safety
| Risk | Control |
|---|---|
| Personal data leaves | Redaction first, including the customer's name; a placeholder is filled in afterwards |
| Prompt injection in a ticket | Text is escaped and fenced as data; output limited to a schema; actions limited to an enum; no tools; a human sends |
| Leaking internal notes | They are never part of the AI input |
| Wrong promises | Prompt forbids promising outcomes; agent reviews |
| Cost | Cached by input hash; rate limited |

## D-16 Pluggable AI provider: rules, Gemini or Claude on Bedrock
**Alternatives.** Amazon Comprehend (sentiment only), one hard-wired provider.
**Why.** Claude on Bedrock keeps data, billing and IAM in AWS, but the AWS free plan does not allow it. Gemini's free tier covers all four AI features. Both sit behind `ITicketAssistant`, use the same prompt and JSON schema, and fall back to the local rule engine, so switching is one setting.
**Cost.** Free-tier data may be read by the provider, so only made-up data is used.

## D-16b An agent must have seen the newest customer message
Replies and "resolve" carry the id of the last customer message on screen. The server refuses if there is a newer one. Otherwise a message written seconds earlier could be buried under an answer that ignores it.

## D-17 Polling instead of WebSockets
**Why.** Decisions take hours; a 20-second delay is invisible. SignalR would need sticky sessions or a Redis backplane with several instances.

## D-18 Same origin for pages and API
No CORS, a Strict cookie works, one deployment.

## D-19 Typed exceptions for expected failures
**Alternatives.** Result objects.
**Why.** Services read as a straight line, and the mapping to HTTP lives in one class.
**Cost.** Exceptions cost microseconds; not relevant at this rate.

## D-20 Real SQL Server in tests
**Alternatives.** EF in-memory provider, SQLite.
**Why.** Filtered indexes, `rowversion`, sequences, triggers and lock hints do not exist there. A test that passes on a different database proves little.

## D-21 Plain CSS
**Alternatives.** Tailwind, a component kit.
**Why.** A small set of tokens and classes is enough, and the look is its own.

## Not chosen on purpose
Redis, message brokers, CQRS, event sourcing, GraphQL, Kubernetes. Each solves a problem this project does not have.
