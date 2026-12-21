# X2. The language follow-ups: nine changes (and three more) the day after six builders reported

Done 2026-12-21, in `C:\code\GitHub\xmlang` only. Nothing committed, nothing packed, nothing
installed. The application repository was read and never written.

| | Before | After |
| --- | ---: | ---: |
| `dotnet test -m:1`, Emlang.Tests | 483 | **615** |
| `dotnet test -m:1`, Xmlang.Tests | 164 | **177** |
| Total, failed, skipped | 647, 0, 0 | **792, 0, 0** |
| em lint rules | 35 | 37 (one error, one warning); two widened |
| xm lint rules | 29 | 30 (one info) |
| `em lint` on the three application specs | `OK` x 3 | `OK` x 3 |
| `xm lint` on the three application documents | 0 errors x 3 | 0 errors x 3; one new info line in one of them |
| `em lean specs/blindbudet.em.yaml` | sha256 `97f8f969...c51f2c5`, 33 565 bytes | **byte-identical** |
| `Lean/LeanTarget.cs` | 495 lines | 435 lines, and its pinned output did not move |
| `x:` steps in `lob-ap.em.yaml` that name a lifecycle rejection | 28 | 0 |

"Before" is the tree as I found it: both CLIs were built from it into a scratch folder before
the first edit, and every before-output below is theirs, not the globally installed tools'.

## 1. A viewer without a persona is advanced only by what nobody in particular causes

**Built.** `XmResolver.Advances` (`src/xmlang/Xmlang/XmResolver.cs:59`): for a null viewer an
event of a slice that has an actor initiator does not advance her; an event of a slice without
one (an automation's, a translator's) does, as before; her own act does (`viewerIsActor`).
`LastAdvancing` follows, since it asks `Advances`. `XmReport` (`XmReport.cs:107` and the
overview loop above it): for her, a person's slice is printed as
`after ✍️ Place Bid (a person's: it does not move a viewer without a persona)` and names no
surface. Specification: the Selection row (`xmlang-spec.md:345`), the non-normative note after
`during` (line 164), the Unidentified viewer row (line 350), the changelog (line 432).

**Tests.** `tests/Xmlang.Tests/ViewerWithoutPersonaTests.cs` (13 tests for changes 1 to 4), on
a new fixture pair `tests/Xmlang.Tests/fixtures/waiting.{em,xm}.yaml`: a made-up quiz with the
fault the three games had (a waiting surface that composes a view with `self:` and declares no
`for:`). Four of them are change 1; one line of `XmResolverTests` D15 turned
(`Advances(null, "✍️ Pay")` is now false).

**Evidence, on the fixture.** `xm resolve --persona none`, the `Quiz.started` block:

```
before                                                    after
  after ✍️ Start Quiz (another role's: it moves her): Card    after ✍️ Start Quiz (a person's: it does not move a viewer without a persona)
  after ✍️ Answer (another role's: it moves her): Waiting     after ✍️ Answer (a person's: it does not move a viewer without a persona)
  after ✍️ Reveal (no actor: it moves everyone): Outcome      after ✍️ Reveal (no actor: it moves everyone): Outcome
```

With the history "opened, joined, started, somebody answered" she is resolved to `Card` (before:
`Waiting`, whose label is "Your answer is in"); after the reveal to `Outcome`, as everybody.

**Evidence, on the three game documents.** The application gave `Väntan` a `for:` in the
meantime, so I ran two sets: the documents as they are, and the same three with
`for: [Värd, Spelare]` taken off `Väntan` again ("faulted": the documents as they were). 27
moments, each asked with `--persona none --position ... --history ...`:

| Game | What has happened | Faulted, before | Faulted, after | As they are, before and after |
| --- | --- | --- | --- | --- |
| BlindBudet | no instance | nothing is bound | the same | nothing is bound |
| | a lobby | bare form `✍️ Join Auction` | the same | the same |
| | started, the round open | `Budgivning` | the same | `Budgivning` |
| | one bid is in | **`Väntan`** | `Budgivning` | `Budgivning` |
| | the round results | **`Väntan`** | `Budgivning` | `Budgivning` |
| | the next round | `Budgivning` | the same | `Budgivning` |
| | one bid in the next round | **`Väntan`** | `Budgivning` | `Budgivning` |
| | the last round results | **`Väntan`** | `Budgivning` | `Budgivning` |
| | ended | `Slutställning` | the same | `Slutställning` |
| Tänk Till Tusen | no instance, a lobby, the round open, the next round, ended | nothing, `✍️ Join Game`, `Pussel`, `Pussel`, `Slutställning` | the same | the same |
| | one answer is in; the round results; the last round results | **`Väntan`** x 3 | `Pussel` x 3 | `Pussel` x 3 |
| Mer eller Mindre | no instance, a lobby, the question open, the direction revealed, the next question, ended | nothing, `✍️ Join Game`, `Riktningsfråga`, `Riktningsavslöjande`, `Riktningsfråga`, `Slutställning` | the same | the same |
| | one direction is in | **`Väntan`** | `Riktningsfråga` | `Riktningsfråga` |
| | one difference is in; the round results | **`Väntan`** x 2 | `Riktningsavslöjande` x 2 | `Riktningsavslöjande` x 2 |

Faulted documents: `Väntan` in 10 of 27 moments before, in 0 after (the 10 are the rows the
builder of K8 counted). Documents as they are: the same answer in all 27, before and after.

**Nothing changed for a viewer with a persona.** With changes 1 and 2 alone built, the full
`xm resolve` output per persona, before against after: `Värd` byte-identical x 3 documents x 2
sets, `Spelare` byte-identical x 3 x 2, and the JSON of every viewer with no last slice
byte-identical x 3 x 2. Only the block of the viewer without a persona differs, and only in the
`after ...` lines shown above (in the documents as they are: one line, in Mer eller Mindre, the
only game where her cell in `started` still holds several surfaces).

## 2. `xm-self-without-for` (info)

**Built.** `XmLinter.LintSurface` (`XmLinter.cs:87-93`): a written surface that composes a view
with `self:` and declares no `for:`; one finding per such view. Specification: a bullet under
"View items and viewer identity with `self`" (line 182) and the rule table (line 416). The name
follows `xm-surface-without-view`.

**On the three documents as they are now:**

| Document | Findings |
| --- | --- |
| `blindbudet.xm.yaml` | none |
| `tank-till-tusen.xm.yaml` | none |
| `mer-eller-mindre.xm.yaml` | 1: `surface 'Riktningsavslöjande' composes 'Direction reveal' with self 'playerDirections.playerId' and declares no for:` (harmless there: the view marks a row nobody has to have) |

On the faulted set it reports 4: the three `Väntan` and `Riktningsavslöjande`. That is the 4
before and 1 after the builder of K8 counted by hand. `lob-ap.xm.yaml` (its two surfaces with
`self:` declare `for:`), the sample and the toy pair: none. Tests: 2 in
`ViewerWithoutPersonaTests`; the "clean" document of `XmLinterTests` had the fault and got
`for: [Owner, Customer]`.

## 3. A bare form at a known position is not "per instance"

**Built.** `XmWorld.Enablement` (`XmResolver.cs:356`). On a surface without `during`: a command
taken in `absent` needs no instance and is taken, whatever is in view (unchanged); every other
command is answered for the instance in view when that instance is of the command's decision
model (`Taken` with its state guards, or `Refused` with the declared rejection), and stays
`PerInstance` with no instance in view or one of another model. Specification: the Enablement
row (line 346). `XmEnablement.PerInstance` says so in its summary (`XmResolved.cs:134`).

**Tests.** 4 in `ViewerWithoutPersonaTests`, one of which holds every such command of the
fixture, for every viewer and position, to `XmResolver.Enablement`: the application's second
table gives no other answer.

**Evidence, the three game documents** (final build against the build after change 1): per
persona 6 lines are new, the join form printed again under each position of the game, where it
now differs. BlindBudet, `Värd`:

```
  Game.lobby     ✍️ Join Auction (bare form)   c JoinAuction: primary; rendered; taken, ask the decider about NameAlreadyTaken; to LobbyVärd
  Game.started   ✍️ Join Auction (bare form)   c JoinAuction: primary; rendered; refused: AuctionAlreadyStarted; to LobbyVärd
  Game.ended     ✍️ Join Auction (bare form)   c JoinAuction: primary; rendered; refused: AuctionAlreadyEnded; to LobbyVärd
```

In the JSON of each game: 12 `perInstance` answers before, 3 after (the three viewers with no
instance in view); the 9 replaced are 3 viewers by 3 positions. No other answer moved: the
remaining changed lines are the `"routed"` key of change 4.

**It reaches further than the games.** The same rule now answers a written surface without
`during`: the detail page of the time-off sample (`RequestDetail`: approve is `taken` at
`awaitingReview` and `refused: RequestNotAwaitingReview` elsewhere, which is right), and the
approver's inbox of `lob-ap` (`ApproverHome`: with a draft invoice in view its row commands say
`refused: InvoiceNotSubmitted`). The second is right only under the reading the specification
now states: a transformer that draws a worklist asks with no instance in view, and is told "per
instance". See decision 5.

## 4. "Routed to a bare form" is the thing itself

**Built.** `XmResolved` (`XmResolved.cs:49`):

```csharp
public sealed record XmResolved(
    IReadOnlyList<XmResolvedSurface> Surfaces,
    XmResolvedSurface? Current,      // was: string? (a name)
    XmResolvedCommand? Routed = null);
```

`Current` is the resolved surface she is on, the same object as the one in `Surfaces`.
`Routed` is the command of the form a viewer without a persona is routed to (D16), with its
enablement and destination; null for a persona, with no instance in view, and where no command
she can send is taken. `XmWorld.Resolve` (`XmResolver.cs:299`), `Selected` (482), `Routed`
(498). The name is dropped as a field: it is `Current.Name`.

One thing the lookup by name could get wrong: the form she is routed to is the default surface
of the command's slice, and that is a bare form only if the slice owes no view. A test builds
the case (the roster composed nowhere): the routed surface has `Kind == Default`, holds the
view and the form, and `Routed` still names the command.

**`xm resolve`.** Text: `Game.lobby: on ✍️ Join Auction, routed there to send JoinAuction`.
JSON: `"current"` stays the name, and a new key `"routed"` follows it (the command's name, or
null): 12 new lines per game document, 1 of them not null. And, from change 3, a surface
without `during` is printed again under a position where an instance in view changes it.
Tests: 3 in `ViewerWithoutPersonaTests`; four pinned outputs of `ResolvedDocumentsTests` were
read line by line and accepted; `README.md` usage line (`shown.Current!.Name`).

## 5. Two sentences of specification

**(a) A persona is held at an instance** (`xmlang-spec.md:352`, the non-normative note on which
persona a viewer is; and the summary of `XmSituation`). I chose **"intended", not a fix**. D6:
the role clause is about roles, and a player holds no host role, so the opening is withheld
from the persona `Spelare`. D16: which persona a viewer is, is the transformer's input, taken
from "the actor identity an instance's events carry for her". Such a persona exists at that
instance. With no instance in view (the catalog) she has acted in nothing that is in view: the
question to put is the one with no persona, and then the opening is rendered to her as to
anyone. The resolver answers for the viewer it is given; a signed-in persona (the accountant)
is held everywhere and must not lose her home, which is why the resolver cannot drop the
persona by itself at `absent`.

**(b) `XmResolver.Enablement`** (`XmResolver.cs:98-110`): its summary says what it costs and
when to prefer `Resolve`. I also removed the cost the brief asked me to describe: it built an
`XmWorld` per call; `EnablementAt` and `StateGuards` are static functions of the Event Model
now (`XmResolver.cs:369`, `384`), so it reads the command's lifecycle and walks its scenarios,
and builds nothing.

## 6. `em-lifecycle-rejection-as-step` (error)

**Built.** `LifecycleAnalysis.CheckStepRejections` (`src/emlang/Emlang/Linting/Lifecycle.cs:564`):
an `x:` step that follows a command in its slice and names the `absent:` rejection of the
command's model, or a name of the command's own `otherwise:` (the one name, or a value of the
mapping). It reads the keys as written, so a command whose model is in doubt is held to it too.
Dialect: rule 7 of "The lifecycle" rewritten ("Declared by naming, and by nothing else", line
161), a bullet "The type of a body" under "What a generator derives" (183), the rule table
(532). New in the model: `EmLifecycle.RejectionsOf(command)` and `EmCommandLifecycle.Refusals()`.

**Migrated.** `rfcs/0001-evidence/lob-ap.em.yaml`: **28 steps deleted in 16 slices** (12
`InvoiceNotFound`, 3 `SupplierNotFound`, 13 names of an `otherwise:`); 1 704 lines to 1 676.
`em lint` on it: the same 38 warnings (`em-view-prop-untraced`), 0 errors, only line numbers
moved. `em lean` on it: 1 117 lines to 1 089, the diff is exactly those 28 `x:` lines and the
hash in the first comment. No sample, no corpus fixture and no other fixture does it. Two
test documents did: the linter's own "clean" document (`LintingTests.Clean` listed
`LobbyAlreadyOpen`; now a body rejection, so that no pinned line number moved) and one mutated
document of `XmLinterV06Tests`.

**The three application specs do not trip it**: `OK (no issues found)` three times.

**Tests.** `SliceIsTheTypeOfTheBodyTests`, 17: the two forms of `otherwise:`, the `absent:`
form, what is allowed, the model's reading, and a theory over the 10 em documents of the
repository.

## 7. `em-invariant-never-exercised` (warning)

**Built.** `Emlang.Predicates.PredicateExercise` (new, 109 lines): `NeverExercised(predicate)`
returns every pair of implications that stand in one conjunction and whose premises are written
as negations of each other, at any depth "exercised" reaches (the body of an `all`, a side of
an `and`, the conclusion of an `implies`; not under `any`, `or`, `not` or a premise, which are
exercised whenever they are checked). "Written as negations": `p` and `not p`; a comparison and
its complement, also with the sides exchanged (`i <= n` with `i > n` or `n < i`); `t is set`
and `t is none`; `a in t` and `a not in t`. Reported from `InvariantAnalysis.ReadPredicate`
(`Invariants.cs:228`). The definition of "exercised" is in the dialect as a table ("What a
predicate means, and when it is checked", from line 473), with the rule (550).

**The corpus.** Rows 31 (BlindBudet) and 47 (Tänk Till Tusen) linted clean and are now reported,
for example:

```
warning: invariant "a resolved lot shows its worth, and it is the worth of its card" of 'Game':
`l.resolved implies l.trueWorth is set` and `not l.resolved implies l.trueWorth is none` stand in
one conjunction, and their premises `l.resolved` and `not l.resolved` exclude each other. A
conjunction is exercised only by a state that exercises both sides, so no state exercises this
one: it holds of every state and says nothing. Write the two implications as two members of
`holds:` [em-invariant-never-exercised]
```

Both are rewritten as members of their own (row 31 as three, row 47 as two); the fixtures lint
clean again; `CorpusTests` counts 26 and 21 predicates where it counted 24 and 20. **Row 39 has
not the shape** and is not reported: see "wrong or unworkable", 1.

**Tests.** `ExercisedTests`, 37. The three application specs: `OK` (their invariants were
written as two members already).

## 8. What a second target had to work out for itself

| | The library now offers | Where |
| --- | --- | --- |
| Which decision model a slice is of | `EmSpec.ModelOf(slice)`: the model of its state element, of its command, or the first its tests give or whose events it names; null for a slice that names none | `EmParser.cs:273` |
| The typed props of a step as written | `EmSpec.FieldsOf(step)`: this occurrence's props, each annotation parsed once (type, default, `(@param)`) | `EmParser.cs:293` |
| What a value in a scenario IS | `EmValues.Read(value, type, types, rangeIsLaw, pins)` returns an `EmReading`: `EmTextReading`, `EmNumberReading`, `EmBoolReading`, `EmCaseReading`, `EmNoneReading`, `EmMintedReading`, `EmGuidReading`, `EmDayReading`, `EmInstantReading`, `EmFixtureReading`, `EmListReading`, `EmRecordReading`, `EmMapReading`, or `EmNotAValue(Problem)`. `EmSpec.Read(testElement, inThen)` reads every prop of a test element against the step that declares it (`EmSpec.Declaring`) | `EmValues.cs` (new, 288 lines); `EmParser.cs:304`, `313` |
| `types:` in an order a target can emit | `EmTypes.Names()` (document order), `EmitOrder()` (a record after the records it holds), `Recursive()` (the records that hold each other) | `EmTypes.cs:192-211` |
| Taken, or nothing declared | `EmLifecycle.Answer` returns `EmAnswer`: `Taken`, `Refused(Rejection)` or `Undeclared`; `Row` is a list of those | `EmLifecycle.cs:37`, `92`, `110` |

**The linter's check is built on the reader.** `TypeAnalysis.CheckTestElement`
(`Linting/Types.cs:471`) calls `EmValues.Read` and reports an `EmNotAValue`; its own
`ValueProblem` and `ScalarProblem` (88 lines) are deleted. `Types.cs` went from 565 lines to
487. The messages of `em-test-value-type` did not change by a character: 483 earlier tests
pin many of them and all pass.

**`minted` is written down.** Both targets knew the bare word that pins presence in a `then`;
the dialect did not. It is in "Values in tests" now (`emlang-dialect.md:329`), with the one
sentence on the one reader (330).

**The Lean target uses all five and derives none.** `Lean/LeanTarget.cs`: `ModelOf` is three
lines over `EmSpec.ModelOf` (line 146); `Types` walks `EmitOrder()` (247); the matrix reads
`Row` (285); a step's props come from `FieldsOf` (328); a value is `EmSpec.Read` rendered (390,
407). Deleted: its own model-of-a-slice, its sort of the records, its second parse of every
annotation, its reading of scalars, days and instants. 495 lines to 435. A test reads the
file and holds that it names none of `ParseProp(`, `TryNumber(`, `TryParse`, `.LifecycleOf(`,
`IsTaken(`.

**Byte identity.** `LeanTargetTests.The_document_is_printed_as_pinned` passed on the first run
after the rewrite; `em lean tests/Emlang.Tests/fixtures/lean-small.em.yaml --namespace Small`
from the built CLI is byte-identical to the pinned file; `em lean specs/blindbudet.em.yaml`
(run from the application repository, its `.emlang.yaml` in force) has the sha256 it had,
`97f8f969e08ededdaa96fe548e43f015f06d1a9487833d4d8deac1cf0c51f2c5`, 33 565 bytes, "23
invariant(s) declared, 23 translated to a Prop".

**Tests.** `SecondTargetTests`, 47.

## 9. Small things

| # | From | What | Where | Tests |
| ---: | --- | --- | --- | --- |
| a | K7 12.6 | `EmHolds.Text` is on one line: white space outside a quoted string collapsed, and the predicate is parsed from that text, so the offsets of the tree are offsets into what a report prints. `PredicateText.OneLine` is public | `Predicates/Predicate.cs:203`, `Invariants.cs:216` | 6 |
| b | K7 12.6 | Two names that would be one generated member are `em-invariant-malformed`: two sentences with the same letters and digits (case ignored), two derived props that differ only in case, a derived prop and a state prop that do. `EmNames.NameKey` is the key, public | `EmAst.cs:104`, `Invariants.cs:72`, `123`, `Types.cs:425-427` | 3 |
| c | K6 9, row 10 | The summary of `XmEnablement.Taken.StateGuards` says that an empty list is "no scenario pair names a guard", not "the body has none" | `XmResolved.cs` | (text) |
| d | K6 9, row 2 | `XmResolver.Enablement` builds no world (change 5) | `XmResolver.cs:110` | change 3's |
| 10 | K9, finding 2 | **An enum case as the default of a record field no longer throws.** The cause: `TypeAnalysis.ValueOf` asked `Types` for the cases while `Types` was still being built. The cases of every enum are now read in the first pass over `types:`, before any field | `Types.cs:138`, `353` | 4: the enum before and after the record; an unknown case is one ordinary `em-type-default` finding and no exception; K9's reproduction lints |
| 11 | K9, finding 3 | **A default on the `phase` prop of a state element is `em-type-default`.** No document of the repository and none of the three application specs writes one (a theory over the 10 em documents; `em lint` `OK` x 3) | `Types.cs:218` | 1 + 10 |
| 12 | K9, 9.3 | **A derived prop may name its parameters**: `totalScore: Guid playerId -> int`. All of them or none; `EmSignature.Names` holds them (null when none are written); a predicate still passes arguments by position. Built, about 25 lines. NOT in the form the lead proposed: see "wrong or unworkable", 2 | `EmTypes.cs:251`, `375` | 6 |

Looked at and left: `xm lint` does not run `em lint` (X1 7.9: undecided, and more than a few
lines once it is decided); `EmSliceChain.Steps` leaves the initiator out (K5 9.8: a target that
needs "the events before the `auto:`" reads the steps as written through `EmSpec.Sources()`
and `FieldsOf`); `em-derived-unused` breaks a build that treats warnings as errors (K7 12.6: a
setting of the application, and the rule is right).

## For the application builder (the package after 0.9.3)

Breaking, with what to change. Line numbers are of the application as I read it today.

**Emlang**

1. **`EmLifecycle.Answer` returns `EmAnswer`, not `string?`; `Row` is
   `IReadOnlyList<KeyValuePair<string, EmAnswer>>`.** `DeciderEmitter.cs:169`,
   `GuardedModel.cs:24`, `HistoryModel.cs:71`: where a null value meant "taken", match
   `EmAnswer.Taken`; where the value was the rejection's name, `EmAnswer.Refused r` and
   `r.Rejection`; `EmAnswer.Undeclared` is the case the generator had no way to see (make it
   `EM0004`). Tests: `LifecycleEmitterTests.cs:220`, `310`, `314`. `IsTaken` is unchanged.
2. **New error `em-lifecycle-rejection-as-step`.** The three specs are clean. From now on a
   lifecycle rejection listed as an `x:` step is `EM0002`; the generator need not guard
   against a lifecycle case in a body's decision type. `lifecycle.RejectionsOf(command)` is
   the set, if the emitter wants it.
3. **New warning `em-invariant-never-exercised`.** The Domain projects treat warnings as
   errors, so the shape is `EM0003` at build time instead of a red run. The three specs are
   clean. `PredicateEmitterTests.cs:225` emits C# for that shape from a tree, which still
   works; a test document that is linted must not hold it.
4. **`em-type-default` refuses a default on `phase`.** Delete the generator's own `EM0004` for
   it (K9, finding 3) and turn the test that pins that message: it is `EM0002` now, with the
   linter's sentence.
5. **An enum default on a record field no longer throws.** Delete the test that pins the crash
   (K9 said: "says what to delete the day it is fixed"). The `EM0001` wrapper stays harmless.
6. **`EmHolds.Text` is one line.** `HistoryInvariants.OneLine` can go.
7. **Two sentences with one name are a lint error.** `HistoryInvariants.Unique` no longer meets
   two sentences that differ in punctuation. Keep it for one case the linter does not see: the
   member number is appended without a separator, so member 1 of "a b" and the sentence "a b 1"
   are both `AB1`.
8. **`EmSignature.Names`** (new, null unless the spec writes `Guid playerId -> int`), and
   `ToString()` prints the names when they are there. With names the generator can declare the
   derived member, which K9 9.3 asked for; a signature without names is still accepted, so the
   generator decides whether to require them.
9. **One reader of scenario values.** `TestsEmitter.Value`, `Scalar`, `Literal`, `IsMinted` and
   `ListLiteral` (`TestsEmitter.cs:287-345`) read a value a second time. Replace them by
   `spec.Read(step, inThen)` and one `switch` over `EmReading` that only renders
   (`EmTextReading` to a quoted string, `EmNumberReading` with its `m` or `(byte)`,
   `EmCaseReading` to `Enum.Case`, `EmFixtureReading` to `Fixtures.X`, `EmMintedReading` to the
   presence assertion, `EmNoneReading` to `null`). Three readings the C# side has no rendering
   for today come with it: `EmGuidReading`, `EmDayReading`, `EmInstantReading`.
10. Additive, nothing to change: `EmSpec.ModelOf`, `FieldsOf`, `Declaring`; `EmTypes.Names`,
    `EmitOrder`, `Recursive`; `EmNames.NameKey`; `PredicateText.OneLine`; `PredicateExercise`
    (the static half of `PredicateEmitter.Exercised`).

**Xmlang**

11. **`XmResolved.Current` is the surface, not its name.** `.Current` becomes `.Current?.Name`
    where a name is compared or labelled: `Xm/Experience.cs:132`; in the tests
    `AlreadyInTheGameTests.cs:151`, `ViewerWhoIsNobodyTests.cs:45`, `97`, `102`, `125`, `128`,
    `176`, `181`, `231`, `266`, `WhoMaySendTests.cs:197`, `XmConformanceTests.cs:156`, `163`.
12. **Delete the lookup by name.** `Experience.RoutedTo` is `Seen(at).Routed?.Command`: no
    search of `Surfaces`, no `Kind: BareForm`, no `Commands[0]`.
    `ViewerWhoIsNobodyTests.cs:45` reads `resolved.Current` directly.
13. **Delete the second enablement table.** The loop that fills `refused[(position, command)]`
    from `XmResolver.Enablement` (`Experience.cs:54`) and the `PerInstance` branch of `Refusal`
    (`:170`): at a game, a bare form's command now arrives `Taken` or `Refused` from `Resolve`.
    `Refusal` is `Rejection(item.Enablement)`. `PerInstance` is left only with no game in view.
    Tests that call `XmResolver.Enablement` for the join (`AlreadyInTheGameTests.cs:144`,
    `ViewerWhoIsNobodyTests.cs:67`, `138`) still pass and can read the resolved command.
14. **A viewer without a persona is not advanced by a person's act.** On the documents as they
    are, all 27 moments resolve as before, so the pinned cases of K8 stand. A test that asserts
    `Advances(em, null, <a person's slice>, false)` is true, or that `LastAdvancing` for a null
    viewer returns a person's slice, turns.
15. **`xm-self-without-for`**: `mer-eller-mindre.xm.yaml` reports one info more
    (`Riktningsavslöjande`). `XmCatalog` fails on errors only. A test that pins "0 errors, 2
    warnings, 1 info" for that document becomes "2 info", or the surface gets a `for:`.
16. **Ask about the catalog with no persona.** Not a change of code: the specification now says
    a persona taken by acting is held at the instance (K6 9, row 6).
17. `xm resolve`: the text prints `, routed there to send <Command>` and prints a surface
    without `during` again under a position that changes it; the JSON has `"routed"`.

## Verification

**Tests.** `dotnet test -m:1`, whole repository, `dotnet build-server shutdown` after every run:

| Project | Before | After | New |
| --- | ---: | ---: | --- |
| Emlang.Tests | 483 | 615 | `SliceIsTheTypeOfTheBodyTests` 17, `ExercisedTests` 37, `SecondTargetTests` 47, `SmallThingsTests` 31 |
| Xmlang.Tests | 164 | 177 | `ViewerWithoutPersonaTests` 13 |
| Total | 647 | **792 passed, 0 failed, 0 skipped** | 145 |

Existing tests changed: the expectations of `Answer` and `Row` (23 lines in 5 files), one
`Advances` line, 13 `.Current` lines, the two counts of `CorpusTests`, one assertion of
`LeanTargetTests` about lob-ap's `x:` lines, two test documents (change 6), one (change 2), and
four accepted snapshots (changes 3 and 4). No test was deleted or weakened.

**`em lint`, my build, working directory the application repository:**

```
specs/blindbudet.em.yaml: OK (no issues found)
specs/mer-eller-mindre.em.yaml: OK (no issues found)
specs/tank-till-tusen.em.yaml: OK (no issues found)
```

Before: the same three lines. `em matrix` on the three: byte-identical.

**`xm lint`, my build.** BlindBudet and Tänk Till Tusen: byte-identical to before. Full output:

```
specs/blindbudet.xm.yaml
warning xm-command-trigger-mismatch: surface 'RundresultatVärd' composes 'AskNextLot' for Värd, and none of them holds the role of one of its actor initiators (auto system): it is rendered to nobody there
warning xm-command-trigger-mismatch: surface 'RundresultatVärd' composes 'EndAuction' for Värd, and none of them holds the role of one of its actor initiators (auto system): it is rendered to nobody there
info    xm-persona-waits: persona 'Spelare' waits in phase 'lobby' of 'Game': JoinAuction, StartAuction are taken there, and her surfaces (LobbySpelare) render her none of them
0 error(s), 2 warning(s), 1 info

specs/tank-till-tusen.xm.yaml
warning xm-command-trigger-mismatch: surface 'RundresultatVärd' composes 'AskNextPuzzle' for Värd, and none of them holds the role of one of its actor initiators (auto system): it is rendered to nobody there
warning xm-command-trigger-mismatch: surface 'RundresultatVärd' composes 'EndGame' for Värd, and none of them holds the role of one of its actor initiators (auto system): it is rendered to nobody there
info    xm-persona-waits: persona 'Spelare' waits in phase 'lobby' of 'Game': JoinGame, StartGame are taken there, and her surfaces (LobbySpelare) render her none of them
0 error(s), 2 warning(s), 1 info

specs/mer-eller-mindre.xm.yaml
info    xm-self-without-for: surface 'Riktningsavslöjande' composes 'Direction reveal' with self 'playerDirections.playerId' and declares no `for:`: it tells the viewer something about herself, and it is also shown to a viewer without a persona, who has no entry of her own
warning xm-command-trigger-mismatch: surface 'RundresultatVärd' composes 'AskNextQuestion' for Värd, and none of them holds the role of one of its actor initiators (auto system): it is rendered to nobody there
warning xm-command-trigger-mismatch: surface 'RundresultatVärd' composes 'EndGame' for Värd, and none of them holds the role of one of its actor initiators (auto system): it is rendered to nobody there
info    xm-persona-waits: persona 'Spelare' waits in phase 'lobby' of 'Game': JoinGame, StartGame are taken there, and her surfaces (LobbySpelare) render her none of them
0 error(s), 2 warning(s), 2 info
```

Two lines are new, both in Mer eller Mindre: the first line (the new rule of change 2, on the
one surface that still composes a view with `self:` and says no `for:`), and the count of the
last line (1 info became 2). `xm resolve` on all three ends with `conformance: never grants,
never removes (3 viewers by 4 positions)`.

**The repository's own documents.**

| Document | `em lint` / `xm lint`, before to after |
| --- | --- |
| `rfcs/0001-evidence/lob-ap.em.yaml` | the same 38 warnings, 0 errors; line numbers moved by the 28 deleted steps (change 6) |
| `rfcs/0001-evidence/lob-ap.xm.yaml` | identical (0 errors, 0 warnings, 10 info) |
| `src/samples/RequestSample/Specs/time-off.{em,xm}.yaml` | identical (`OK`, `OK`); the sample project builds, 0 warnings |
| `tests/Emlang.Tests/fixtures/`: `backwards`, `ring`, `lean-small`, the three `corpus-*` | identical (the two corpus fixtures after their rewrite: `OK`, as before it) |
| `tests/Xmlang.Tests/fixtures/toy.{em,xm}.yaml` | identical |
| `tests/Xmlang.Tests/fixtures/waiting.{em,xm}.yaml` | new: 0 errors, 7 warnings (`em-view-prop-untraced`); 0 errors, 0 warnings, 2 info |

**The application's documents did not move under the comparison.** Somebody committed in the
application repository while I worked (142 changed files at my start, 1 at my end). I ran the
before-binaries a second time at the end: `em lint`, `xm lint` and `xm resolve` per persona on
the three games, and `em lean` on BlindBudet, gave byte for byte what they gave at the start.

**The four owner files.** `git diff -- BOARD.md rfcs/0001-evidence/design-first-PROTOCOL.md
rfcs/emlang-evidence/PLAN.md rfcs/xmlang-0002-frontend-architecture.md`, taken before the first
edit and after the last test run: byte-identical, 35 818 bytes, sha256
`d1bd9bc5c9355b6a576456a394fe09d98a4c728d7fece5e03d3e4da1c8cc81d6`; the sha256 of each file is
what it was. In the Emlang library only `Linting/EmAst.cs` names the YAML library (the test
that reads the sources for it passes).

## Decisions nothing settled

1. **Her own act advances her** (`viewerIsActor` with a null viewer stays true). A viewer who
   acted is normally a persona by then; where no persona holds her role, her act still is hers.
2. **An observer is a persona.** A persona without roles (`Gäst` of the toy) is still advanced
   by every event, as before: the ruling is about the viewer without a persona, and the brief
   forbids changing an answer for a viewer with one. The same argument ("a player's answer is
   not hers to be moved by") applies to her. The owner's call.
3. **For her, a person's slice names no surface in the overview.** The persona's line says
   where she would be if she sent it; a viewer without a persona who sends it has become one.
4. **`xm-self-without-for`**: one finding per view, on any written surface, bound or not.
5. **Change 3 holds for every surface without `during`, not only for a bare form.** The brief's
   title says "a bare form"; K6's proposal and the application's own table say "a surface
   without `during`", and a written detail page without `during` (the sample has one) needs
   the answer as much as a bare form does. The price is the inbox: asked with an invoice in
   view, a worklist's row command is answered for that invoice. I wrote the reading into the
   specification (a worklist is asked about with no instance in view) and did not special-case
   `Kind`. If the owner prefers the narrow rule it is one condition in `XmWorld.Enablement`.
6. **A command taken in `absent` stays taken with an instance in view.** Opening a new game on
   the catalog must not answer "a game already exists" for the game she happens to look at.
7. **`Current` became the surface (breaking); `Routed` is the command.** I dropped the name
   rather than add a field beside it: one fact, one place. The routed surface is found by kind
   and slice, not by name, so a written surface that shares a slice's name cannot be mistaken.
8. **5 (a): "intended".** See change 5.
9. **5 (b): I removed the cost and described what is left**, instead of describing the cost.
10. **Change 6 is per command.** Another command's `otherwise:` name, and another model's
    `absent:`, may be a step: lob-ap's `Draft Invoice` lists `SupplierNotFound`, and there the
    invoice body answers it. A stricter rule ("no step names any lifecycle rejection of the
    document") would have forced a rename there and says more than rule 6 does.
11. **Change 7 names four forms of negation and solves nothing.** It also means that an
    invariant with this warning is not checked for `em-invariant-only-phase` (the analysis
    reports one thing per invariant).
12. **What is no value is a reading too** (`EmNotAValue`, in the linter's words), so the
    linter and a target ask one function. `minted` is decided by where the element stands
    (`inThen`), whatever the type, except on an enum: both targets did exactly that.
13. **A value under a type that is not declared** reads by its shape (a bare word a fixture,
    a list a list); the linter has reported the type.
14. **A record that holds only itself is not "recursive"**, as in the Lean target before.
15. **A name's key is its letters and digits, lower-cased**, and `_` is dropped with the rest.
    That is a little stricter than either generator (`total_score` and `totalScore` are one
    key) and independent of both. The collisions reuse `em-invariant-malformed`.
16. **A default on any state prop named `phase`** is refused, also when its type is wrong.
17. **The finding order of the linter did not change** for change 10: the cases are read in a
    first pass, the findings about them are still reported where they were.

## Where DESIGN.md, the specifications or an earlier builder's wish turned out wrong or unworkable

1. **Row 39 of the corpus has not the shape** (K7 12.2, and my brief). It is
   `(q.scored implies q.correctDifference is set) and (all (_, g) in q.differences, g >= 0)`:
   one implication and a quantifier, in the proposal's table and in the fixture alike. A
   scored question with one guess exercises both sides. Two rows are reported, not three; a
   test says so.
2. **`totalScore: (playerId: Guid) -> int` cannot be written.** A colon followed by a space
   ends a plain YAML scalar: the form needs quotes around every signature. It is the reason
   the quantifier's separator is a comma (DESIGN, ruling 5). Built as `Guid playerId -> int`,
   one spelling.
3. **Rule 7 of DESIGN** ("allowed and adds nothing") is reversed, as its own amendment 5
   foresaw. With it goes S8's point 5 of "what the notation had assumed": the Lean notation
   need not leave lifecycle rejections out of a slice's own any more. **The Lean spike's
   generated lob-ap moves** (28 `x:` lines and the stamp); BlindBudet's does not.
4. **DESIGN's first definition of "exercised"** ("an outermost `all` never given an element,
   the premise of an outermost `implies` never true") was still the dialect's text. Replaced
   by amendment 6, as a table.
5. **The brief on `Enablement`**: "it builds a world per call" was true and is not any more.
6. **The brief on change 3**: "(a bare form)". See decision 5.
7. **X1's D8 text** ("for every other command both steps apply to the instance the command
   addresses") was right and silent about which instance. The application read "per instance"
   and kept a table.
8. **K8 6, row 1** proposed the lint rule and counted 4 and 1 by hand: both numbers hold.
9. **"Only `EmAst.cs` may name the YAML library"** is true of the Emlang library. The xm
   library has its own reader (`XmParser.cs`), as before; I did not touch it.

## What I could not do

- **Run the application against this build.** Its repository is read-only for me and nothing
  is packed. The list above is read off its source, not compiled.
- **Elaborate the new lob-ap output in Lean.** The bench is in the application repository.
- **Decide for the owner**: the observer (decision 2), the narrow or the wide rule for a
  worklist (decision 5), what a stranger sees at the round results (K8 2.4, untouched).
- **A solver.** `x > 0` and `x < 0` exclude each other and are not found.
- **Lint `minted` outside a `then`**: there it reads as the name of a fixture, and the
  application's generator refuses it. A rule would be new behaviour nobody asked for.
- **`xm lint` running `em lint`**, and initiators in `EmSliceChain` (change 9, left).
- The scratch outputs (before and after binaries, every lint and resolve output, the faulted
  documents) are in the session's scratch directory, not in the repository.

## For the article

Five people used the language for a day and each came back with a short list; twelve items,
none larger than a function, and the longest job among them was deleting, not adding: the
linter and the Lean printer each had their own reading of a scenario value, and now there is
one, 78 and 60 lines shorter, with the printed bytes unchanged. Two of the reports were wrong
in a way only building could show: a row said to be unexercisable was not, and a syntax the
lead proposed cannot be written in YAML without quotes, for the same reason the language chose
a comma a day earlier. One fix reached further than its report: making a join form at a
started game say "already started" also changed what an approver's inbox says about a draft
invoice, in a document nobody had mentioned. And the rule that took the most care was the
smallest: a viewer who is nobody is moved only by what nobody in particular causes, one
condition in one function, with 27 moments in three games and two personas diffed byte for
byte to show that nobody else was moved at all.
