# RequestSample: Time-Off Request Workflow

A small example of **emlang + xmlang in practice**: two specs, a decider written by hand in the shape the specs determine, and a minimal HTTP API that walks one request through its lifecycle.

What is here, and what is not:

| Here | Not here |
| --- | --- |
| `Specs/time-off.em.yaml`: the Event Model, with typed props, a declared lifecycle and two invariants. `em lint` finds nothing in it | A source generator. The records and the guards in `Domain/` are hand-written |
| `Specs/time-off.xm.yaml`: the Experience Model (personas, surfaces, journeys, labels, tokens) | An interpreter that renders the surfaces. Nothing in this sample reads the surfaces to draw a screen |
| `Domain/Decider.cs`, `Domain/State.cs`: the decider, the state and the two invariants as C# | Tests. The Given-When-Then cases of the spec are not turned into tests here |
| `Web/Program.cs`: five endpoints over an in-memory event store | Persistence, authentication, a user interface |

The sample references the library **by project** (`RequestSample.csproj` points at `src/xmlang/Xmlang`), so it reads its specs with the parsers as they stand in this repository. At start it prints what it read: the elements, the positions of the lifecycle and the invariants.

## The specs

### Event Model (`time-off.em.yaml`)

Four state-change slices and one decision model, `Request`. Every prop is one annotation in the type grammar; the phase enum is declared once, in the root `types:` section. Every command says in which positions it is taken and what answers elsewhere; every event says which phase it enters. The state element declares what must hold of a request after every accepted decision.

```yaml
types:
  RequestPhase: pending | awaiting_review | approved | rejected

slices:
  ✍️ Approve Request:
    steps:
      - a: 🧑‍💼 manager /Assigned Requests
      - c: ApproveRequest
        props: { requestId: Guid, managerId: Guid }
        during: awaiting_review
        otherwise: RequestNotAwaitingReview
      - x: NotAssignedToYou
      - e: Request / Approved
        props: { requestId: Guid, approvedBy: Guid, approvedAt: DateTimeOffset }
        enters: approved

  👀 Decision Model:
    steps:
      - s: Request
        absent: RequestNotFound
        props:
          startDate: DateOnly
          endDate: DateOnly
          phase: RequestPhase
          managerId: Guid?              # none until a reviewer is assigned
        invariants:
          a request ends no earlier than it starts:
            holds: startDate <= endDate
          a request under review or decided has a reviewer:
            during: [awaiting_review, approved, rejected]
            holds: managerId is set
```

From the repository root:

```bash
dotnet run --project src/emlang/Emlang.Cli -- lint src/samples/RequestSample/Specs/time-off.em.yaml     # OK (no issues found)
dotnet run --project src/emlang/Emlang.Cli -- matrix src/samples/RequestSample/Specs/time-off.em.yaml   # 4 commands by 5 positions = 20 cells
```

`Domain/Decider.cs` is written the way a generator derives it from the spec: the guard on the position first (absent, then the phase), then the body. `Domain/State.cs` holds the state prop for prop (a prop the spec types `T?` is nullable) and the two invariants as predicates, named by their sentences.

### Experience Model (`time-off.xm.yaml`)

What users see and do: surfaces compose views and commands of the Event Model, with the judgments an Event Model leaves out.

```yaml
surfaces:
  RequestDetail:
    for: [Manager]
    compose:
      - v: State / Request
        fields:
          primary: [employeeId, startDate, endDate, reason]
          secondary: [phase, createdAt]
      - c: ApproveRequest
        prominence: primary
        confirm: true           # friction on a consequential action
        then: PendingRequests   # where the manager is returned to
```

`xm lint` resolves every reference of this document against the Event Model and reports nothing. `xm resolve` prints what each persona is shown in each position of a request: the Defaults of the specification, computed from the two documents.

```bash
dotnet run --project src/xmlang/Xmlang.Cli -- lint src/samples/RequestSample/Specs/time-off.xm.yaml      # OK (no issues found)
dotnet run --project src/xmlang/Xmlang.Cli -- resolve src/samples/RequestSample/Specs/time-off.xm.yaml   # 3 viewers by 5 positions
```

A persona holds a list of roles (`roles: [manager]`); a command is rendered to her only if one of them is the role of one of the command's actors. `SubmitRequest` is composed on `RequestHistory`, which both personas see: the requester is rendered it, the manager is not.

## Railway-Oriented Programming

A command ends in events or in exactly one named rejection. Some rejections are the lifecycle's (the guard returns them before the body runs), the others are the body's (guards on data):

```
SubmitRequest
  ├─ events:    Created
  ├─ rejection: InvalidDateRange            (the body: a guard on data)
  └─ rejection: RequestAlreadySubmitted     (the lifecycle: otherwise)

ApproveRequest
  ├─ events:    Approved
  ├─ rejection: NotAssignedToYou            (the body: a guard on data)
  ├─ rejection: RequestNotFound             (the lifecycle: absent)
  └─ rejection: RequestNotAwaitingReview    (the lifecycle: otherwise)
```

A boolean does not carry this: each rejection needs its own answer in the interface. The API answers a rejection with status 400 and its name.

## Running it

```bash
dotnet run --project src/samples/RequestSample
```

Then, with the address the run prints:

```bash
# Submit a request (answers 201 with the request id)
curl -X POST http://localhost:5000/requests \
  -H "Content-Type: application/json" \
  -d '{"employeeId":"550e8400-e29b-41d4-a716-446655440000","startDate":"2026-10-01","endDate":"2026-10-05","reason":"vacation"}'

# Read it: the folded state, and the invariants it breaks (none)
curl http://localhost:5000/requests/{id}

# Approving a pending request is refused by the lifecycle: 400 RequestNotAwaitingReview
curl -X POST "http://localhost:5000/requests/{id}/approve?managerId=550e8400-e29b-41d4-a716-446655440001"

# Assign a reviewer, then approve (or: /reject?managerId=...&reason=...)
curl -X POST "http://localhost:5000/requests/{id}/assign?managerId=550e8400-e29b-41d4-a716-446655440001"
curl -X POST "http://localhost:5000/requests/{id}/approve?managerId=550e8400-e29b-41d4-a716-446655440001"
```

## Articles

- **The Spec Is the Product**: why deterministic generators on the backend matter. Read at [chronograph](https://martinrl.github.io/chronograph/the-spec-is-the-product).
- **The Screens Left the Repo, and Nothing Replaced Them**: why interpretation over generation for UI. Read at [chronograph](https://martinrl.github.io/chronograph/the-screens-left-the-repo).

Both arguments are made in full in an application that has a generator and an interpreter. This sample is the smaller thing: the two specs, and a decider that follows them by hand.

---

**Design decisions:**

- **In-memory state only.** This shows the logic, not persistence.
- **No background jobs.** Assignment is a command a manager sends.
- **Hand-written, in the shape of generated code.** The point of the sample is that the spec leaves little to decide: the guards, the phase each event enters and the two invariants are read off it.
