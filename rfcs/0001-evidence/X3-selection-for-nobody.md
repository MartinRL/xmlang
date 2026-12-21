# X3. Selection for nobody: one rule again

Done 2026-12-21, 18:40 to 19:10, in `C:\code\GitHub\xmlang` only. Nothing committed, nothing
packed, nothing installed. The application repository was read and never written. The four
files of the owner's were not touched.

**The question.** What is the right selection rule for a viewer without a persona, now that
the host sends "next" and "end" and the round results are for everyone?

**The answer.** The rule everybody else already has. *An event advances every viewer but a
peer.* She holds no role, so she is nobody's peer, and every event advances her. The clause
written for her this morning ("she is advanced only by what nobody in particular causes") is
withdrawn: on the decided documents it misses 9 of the 39 moments of the owner's table, and on
the documents as they are it changes the surface at none of them. The guard against a waiting
surface for nobody in particular is the document's `for:` and the lint info, not the rule.

| | Before (the tree as I found it, packed as 0.9.4) | After |
| --- | ---: | ---: |
| Moments of the owner's table reached, three games, two rounds | 30 of 39 | **39 of 39** |
| Clauses of the selection rule that name the viewer without a persona | 1 | **0** |
| `dotnet test -m:1`, Emlang.Tests | 615 | 615 |
| `dotnet test -m:1`, Xmlang.Tests | 177 | **271** |
| Total, failed, skipped | 792, 0, 0 | **886, 0, 0** |
| `xm resolve`, every persona, six documents, text and JSON | | byte-identical, 30 files of 30 |
| `xm resolve`, the viewer without a persona, the same six | | 11 files of 12 identical; one line differs in one |

"Before" is the tree as I found it: both CLIs were built from it into a scratch folder before
the first edit. Rule A below is that build, rule B is the build after the change. There never
was a switch in the source: two builds, one script.

## 1. The decided documents

`tests/Xmlang.Tests/fixtures/games-decided/`: the six application documents of today
(`specs/{blindbudet,mer-eller-mindre,tank-till-tusen}.{em,xm}.yaml`), copied, with the two
decisions applied and nothing else.

| Document | Changed | Lines |
| --- | --- | --- |
| each `.em.yaml` | the initiator of "next" and of "end": `- auto: ⚙️ System / Next lot` becomes `- a: 🧑‍🏫 host /Round scores` | 2 changed |
| each `.em.yaml` | `hostPlayerId: Guid` on the event of each of the two slices (**forced**, see below) | 2 added |
| each `.xm.yaml` | `for: [Spelare]` deleted on `RundresultatSpelare` | 1 deleted |
| each `.xm.yaml` | the trailing comment `# see finding 3 ...` on the two composed commands | 2 trimmed |

**The judgment: the initiator carries `Round scores`.** It is the view the round-results screen
reads, the same name in the three games, and the terminal view of the scoring slice. The older
initiators of the same documents carry the screen's slice name instead (`/Auction lobby`,
`/Lot`, `/Question`); by that convention it would be `/Round results`. Both are free text to
both linters (section 8, item 6), so nothing depends on the choice.

**Forced by the dialect: six actor props.** With only the six initiators changed `em lint`
answers two errors per document:

```
blindbudet.em.yaml:1003:9: error: event 'NextLotStarted' in an actor-initiated slice carries no actor prop (<verb>By or <role>Id for host) [em-actor-identity]
blindbudet.em.yaml:1067:9: error: event 'AuctionEnded' in an actor-initiated slice carries no actor prop (<verb>By or <role>Id for host) [em-actor-identity]
```

Rule 8 of the decider dialect: every event of a slice with an actor says who acted. I added
`hostPlayerId: Guid`, written as `AuctionStarted` / `GameStarted` already write it. The six
events: `NextLotStarted`, `AuctionEnded`; `NextQuestionStarted`, `GameEnded`;
`NextPuzzleStarted`, `GameEnded`.

**Lint, with the application's rule set** (`.emlang.yaml`: it ignores `em-view-prop-untraced`):

| Document | `em lint` | `xm lint` before the decisions | `xm lint` decided |
| --- | --- | --- | --- |
| blindbudet | `OK` | 0 errors, 2 warnings, 1 info | **0 errors, 0 warnings, 2 info** |
| tank-till-tusen | `OK` | 0 errors, 2 warnings, 1 info | **0 errors, 0 warnings, 2 info** |
| mer-eller-mindre | `OK` | 0 errors, 2 warnings, 2 info | **0 errors, 0 warnings, 3 info** |

The two warnings per document were `xm-command-trigger-mismatch` (the host's surface composed
two commands only an automation could send). The info that is new in each is
`xm-self-without-for` on `RundresultatSpelare` (section 8, item 3).

## 2. The measurement

A game of two rounds, a host who also plays and one player, on the decided documents. At every
moment the resolver is asked what `xm resolve --persona none --position <the game's phase>
--history <the slices so far>` answers: the last advancing slice is derived from the history,
as an application derives it. **Target** is the owner's table. **Rule A**: a viewer without a
persona is advanced only by an event whose slice has no actor initiator (the tree as I found
it). **Rule B**: the rule of 0.9.3, one rule for everybody; it is the rule I chose, so its
column is also "my rule". An answer that misses the target is bold.

**BlindBudet** (`blindbudet`)

| | What has happened | Target | Rule A | Rule B, my rule |
| ---: | --- | --- | --- | --- |
| 1 | a lobby | routed to the join form | the form `✍️ Join Auction` | the form `✍️ Join Auction` |
| 2 | a player has joined the lobby | routed to the join form | the form `✍️ Join Auction` | the form `✍️ Join Auction` |
| 3 | the host has started: round 1 is open | `Budgivning` | `Budgivning` | `Budgivning` |
| 4 | round 1: the player has bid | `Budgivning` | `Budgivning` | `Budgivning` |
| 5 | round 1: the host has bid too | `Budgivning` | `Budgivning` | `Budgivning` |
| 6 | round 1 is scored | `RundresultatSpelare` | `RundresultatSpelare` | `RundresultatSpelare` |
| 7 | the host has pressed next: round 2 is open | `Budgivning` | **`RundresultatSpelare`** | `Budgivning` |
| 8 | round 2: the host has bid | `Budgivning` | **`RundresultatSpelare`** | `Budgivning` |
| 9 | round 2: the player has bid too | `Budgivning` | **`RundresultatSpelare`** | `Budgivning` |
| 10 | round 2 is scored | `RundresultatSpelare` | `RundresultatSpelare` | `RundresultatSpelare` |
| 11 | the host has pressed end | `Slutställning` | `Slutställning` | `Slutställning` |

**Tänk Till Tusen** (`tank-till-tusen`)

| | What has happened | Target | Rule A | Rule B, my rule |
| ---: | --- | --- | --- | --- |
| 1 | a lobby | routed to the join form | the form `✍️ Join Game` | the form `✍️ Join Game` |
| 2 | a player has joined the lobby | routed to the join form | the form `✍️ Join Game` | the form `✍️ Join Game` |
| 3 | the host has started: round 1 is open | `Pussel` | `Pussel` | `Pussel` |
| 4 | round 1: the player has answered | `Pussel` | `Pussel` | `Pussel` |
| 5 | round 1: the host has answered too | `Pussel` | `Pussel` | `Pussel` |
| 6 | round 1 is scored | `RundresultatSpelare` | `RundresultatSpelare` | `RundresultatSpelare` |
| 7 | the host has pressed next: round 2 is open | `Pussel` | **`RundresultatSpelare`** | `Pussel` |
| 8 | round 2: the host has answered | `Pussel` | **`RundresultatSpelare`** | `Pussel` |
| 9 | round 2: the player has answered too | `Pussel` | **`RundresultatSpelare`** | `Pussel` |
| 10 | round 2 is scored | `RundresultatSpelare` | `RundresultatSpelare` | `RundresultatSpelare` |
| 11 | the host has pressed end | `Slutställning` | `Slutställning` | `Slutställning` |

**Mer eller Mindre** (`mer-eller-mindre`)

| | What has happened | Target | Rule A | Rule B, my rule |
| ---: | --- | --- | --- | --- |
| 1 | a lobby | routed to the join form | the form `✍️ Join Game` | the form `✍️ Join Game` |
| 2 | a player has joined the lobby | routed to the join form | the form `✍️ Join Game` | the form `✍️ Join Game` |
| 3 | the host has started: round 1 is open | `Riktningsfråga` | `Riktningsfråga` | `Riktningsfråga` |
| 4 | round 1: the player has guessed the direction | `Riktningsfråga` | `Riktningsfråga` | `Riktningsfråga` |
| 5 | round 1: the host has guessed it too | `Riktningsfråga` | `Riktningsfråga` | `Riktningsfråga` |
| 6 | round 1: the direction is revealed | `Riktningsavslöjande` | `Riktningsavslöjande` | `Riktningsavslöjande` |
| 7 | round 1: the player has sized the difference | `Riktningsavslöjande` | `Riktningsavslöjande` | `Riktningsavslöjande` |
| 8 | round 1: the host has sized it too | `Riktningsavslöjande` | `Riktningsavslöjande` | `Riktningsavslöjande` |
| 9 | round 1 is scored | `RundresultatSpelare` | `RundresultatSpelare` | `RundresultatSpelare` |
| 10 | the host has pressed next: round 2 is open | `Riktningsfråga` | **`RundresultatSpelare`** | `Riktningsfråga` |
| 11 | round 2: the host has guessed the direction | `Riktningsfråga` | **`RundresultatSpelare`** | `Riktningsfråga` |
| 12 | round 2: the player has guessed it too | `Riktningsfråga` | **`RundresultatSpelare`** | `Riktningsfråga` |
| 13 | round 2: the direction is revealed | `Riktningsavslöjande` | `Riktningsavslöjande` | `Riktningsavslöjande` |
| 14 | round 2: the host has sized the difference | `Riktningsavslöjande` | `Riktningsavslöjande` | `Riktningsavslöjande` |
| 15 | round 2: the player has sized it too | `Riktningsavslöjande` | `Riktningsavslöjande` | `Riktningsavslöjande` |
| 16 | round 2 is scored | `RundresultatSpelare` | `RundresultatSpelare` | `RundresultatSpelare` |
| 17 | the host has pressed end | `Slutställning` | `Slutställning` | `Slutställning` |

Rule A misses the same three moments in each game: from the host's "next" until the next event
that nobody in particular causes. "Next" is a person's act now, so under rule A it does not
advance her; the last event that did was the scoring; she reads the previous round's results
while the table plays the next round. In BlindBudet and Tänk Till Tusen that lasts the whole
round, in Mer eller Mindre until the direction is revealed. Rule B reaches the target at all
39.

Why rule B does not put her on the waiting surface: a player's answer does advance her, but its
slice ends in the waiting view, and no surface of her cell composes that view (`Väntan` is
`for: [Värd, Spelare]`). An event qualifies only if a surface of the viewer's cell composes its
slice's terminal view, so the answer is passed over and the last qualifying event is still the
start (or "next", or the reveal of the direction). That sentence of the selection default is
as old as the default. It was all the protection she needed once the document said for whom
the waiting surface is.

## 3. The rule I chose

In the specification's words (`xmlang-spec.md`, "Navigation and enablement defaults", the row
"Selection within a cell"):

> An event advances every viewer but a peer: it does not advance a viewer who holds one of the
> roles of its slice's actor initiators when another viewer was its actor. So her own act
> advances her, an event whose slice has no actor initiator (an automation's or a
> translator's) advances everyone, and a viewer who holds no role (an observer, a viewer
> without a persona) is advanced by every event.

In the resolver (`XmResolver.Advances`, `src/xmlang/Xmlang/XmResolver.cs:58`):

```csharp
if (viewerIsActor)
    return true;
var actors = em.Initiators.Where(i => i.Slice == slice && i.IsActor()).Select(i => i.NormalizedRole);
return !XmWorld.RolesOf(viewer).Any(actors.Contains);
```

Why it is true and not only sufficient: a peer's event does not move a viewer because she has
that same act of her own still to do, and another's doing it leaves her where she is. A viewer
who holds no role has no act of her own. She follows the instance.

**Why rule A loses.**

1. It misses 9 of 39 moments (section 2), and the 9 are the ones a watcher would notice most:
   the table has moved on and her screen has not.
2. It needs a clause for one viewer, and the brief's test for such a clause is a moment that no
   simpler rule gets right. There is none. On the decided documents rule B is right wherever
   rule A is right. On the documents as they are the two rules give the same surface at all 39
   moments: since `Väntan` got its `for:`, the clause has changed no answer anywhere. Three
   remedies were applied to one fault this morning (the `for:`, the lint info, the clause);
   the first was enough, the second watches for the next one, and the third was dead weight
   that turned into a defect the moment a person took over an automation's job.
3. It split two viewers who are in the same situation: an observer (a persona without roles)
   was advanced by every event, a viewer without a persona was not. X2 left that to the owner
   as decision 2. Under one rule the question does not arise.

**Why there is no third rule.** Rule B reaches every moment, so a third rule could only be
simpler than "every viewer but a peer", and I found none that is.

**What rule B costs.** On a document with the fault (a surface that says "you" and declares no
`for:`) a player's answer lands the viewer without a persona on that surface again. The
fixture `waiting` still has the fault and the tests say what happens: `Waiting`, and
`xm-self-without-for` reports exactly that surface; with `for: [Host, Player]` she keeps the
card. The specification says in three places that the rule has no clause for this and that the
finding is the guard.

## 4. What changed for `Värd` and `Spelare` through the two decisions alone

**The surface they are on: nothing.** The same 39 moments, asked for the host (her own acts
marked as hers) and for the player, on the documents as they are and on the decided ones: the
same surface in all 78 answers. `DecidedGamesTests` holds the 78.

**The full `xm resolve` output per persona, as they are against decided** (BlindBudet; the other
two games differ only in names):

| Persona | Lines | What |
| --- | --- | --- |
| `Värd` | 2 changed | `c AskNextLot: primary; withheld; ...` and `c EndAuction: primary; withheld; ...` are now `rendered`. Enablement (`taken, ask the decider about LotNotResolved, NoNextLot` / `LotsRemain`) and destination (`to Budgivning` / `to Slutställning`) are unchanged |
| `Värd` | 1 changed | `after ✍️ Next Lot (no actor: it moves everyone): Budgivning` is now `after ✍️ Next Lot (her role's: it moves her when she sends it, not when a peer does): Budgivning` |
| `Värd` | 2 added | `RundresultatSpelare` and its view are listed in her `started` cell too. She is still on `RundresultatVärd`: it renders her a command taken there, and it comes first |
| `Spelare` | 1 changed | `after ✍️ Next Lot (no actor: it moves everyone): Budgivning` is now `(another role's: it moves her)`: the same surface, another reason |
| both | 6 added | three default surfaces holding the processor's todo list (section 8, item 2) |

**One consequence for the host.** "Next" and "end" are her role's acts now, so their events
advance her as their actor and not as a peer's would: the history must say that she sent them.
Asked without that mark, the resolver leaves her on `RundresultatVärd` after her own "next"
(measured; the same under both rules). There is one host, so the mark is always true; an
application that recorded "next" as the system's act must record it as hers.

**Rule A against rule B for a viewer with a persona: no difference.** Per persona, text and
JSON, three games, both document sets: 24 files byte-identical. Moment by moment, both
personas, both document sets: 156 answers identical.

## 5. Proof that nobody else moved

Full `xm resolve <document> --persona <each>` as text and as `--json`, with the build before
the change and the build after it, on the three application documents **as they are in the
application repository today**, on `rfcs/0001-evidence/lob-ap`, on the time-off sample and on
the toy pair.

| Document | Personas, text and JSON | The viewer without a persona | All viewers as JSON | `xm lint` |
| --- | --- | --- | --- | --- |
| `blindbudet` | `Värd`, `Spelare`: identical | text identical, JSON identical | identical | identical |
| `tank-till-tusen` | `Värd`, `Spelare`: identical | text identical, JSON identical | identical | identical |
| `mer-eller-mindre` | `Värd`, `Spelare`: identical | **text: 1 line**; JSON identical | identical | identical |
| `lob-ap` | `Clerk`, `Approver`, `Controller`, `Admin`: identical | text identical, JSON identical | identical | identical |
| time-off sample | `Requester`, `Manager`: identical | text identical, JSON identical | identical | identical |
| toy pair | `Kund`, `Ägare`, `Gäst` (an observer): identical | text identical, JSON identical | identical | identical |

15 personas, 30 files, 30 byte-identical. The viewer without a persona: 12 files, 11
byte-identical. The one diff, complete:

```
mer-eller-mindre, viewer without a persona, Game.started
-    after ✍️ Start Game (a person's: it does not move a viewer without a persona)
+    after ✍️ Start Game (another role's: it moves her): Riktningsfråga
```

It is the overview's line for a person's slice: under rule A it named no surface, under rule B
it names the surface the slice moves her to. It appears only in Mer eller Mindre because only
there her `started` cell holds several surfaces today; the four snapshots of
`ResolvedDocumentsTests` did not move.

**Moment by moment on the documents as they are** (`--history`, the same 39 moments): the same
surface at all 39 under both rules. At 11 of them the first line of the output differs in what
it says advanced her (`Game.started: on Budgivning` is now
`Game.started, after ✍️ Start Auction: on Budgivning`): the start is a person's act, and it
advances her again. The surface is the one the fallback picked before.

**The fixture `waiting`** (it carries the fault on purpose) is the one place where the answer
itself moves, as intended:

```
-    after ✍️ Start Quiz (a person's: it does not move a viewer without a persona)
-    after ✍️ Answer (a person's: it does not move a viewer without a persona)
+    after ✍️ Start Quiz (another role's: it moves her): Card
+    after ✍️ Answer (another role's: it moves her): Waiting
```

## 6. Files changed, tests before and after

| File | Change |
| --- | --- |
| `src/xmlang/Xmlang/XmResolver.cs` | `Advances`: the clause for a null viewer is gone (one `if`, one condition, and the summary). Nothing else |
| `src/xmlang/Xmlang/XmReport.cs` | the overview names a surface after every slice again; `Moves` lost its third wording |
| `xmlang-spec.md` | the Selection row, the Unidentified viewer row, the non-normative note after `during`, the bullet on `self` without `for:`, a changelog entry (the entry of this morning is kept and marked withdrawn) |
| `tests/Xmlang.Tests/ViewerWithoutPersonaTests.cs` | the four tests of "what advances her" are five: every event advances her as it advances an observer; on the faulted document she lands on `Waiting` and the finding is the guard; with the remedy she keeps the card; the personas as before; the overview |
| `tests/Xmlang.Tests/XmResolverTests.cs` | D15: one assertion turned back (`Advances(null, "✍️ Pay")` is true), two comments |
| `tests/Xmlang.Tests/fixtures/waiting.xm.yaml` | three comment lines: what the fault now does |
| `tests/Xmlang.Tests/DecidedGamesTests.cs` | **new**, 93 cases |
| `tests/Xmlang.Tests/fixtures/games-decided/` | **new**, six documents |
| `rfcs/0001-evidence/X3-selection-for-nobody.md` | **new**, this file |

Not changed: `XmResolved.cs`, `XmLinter.cs`, the CLI, the four pinned outputs, `README.md`, X2.

`DecidedGamesTests`, per game: the documents lint (3); the viewer without a persona at every
moment (39); the moment that chose the rule (3); the host and the player at every moment (39);
"next" and "end" are the host's to send, and nobody else's (3); the round results are for
everyone (3); the todo list that is left over (3).

| | Before | After |
| --- | ---: | ---: |
| Emlang.Tests | 615 | 615 |
| Xmlang.Tests | 177 | 271 (+93 `DecidedGamesTests`, +1 `ViewerWithoutPersonaTests`) |
| Total, failed, skipped | 792, 0, 0 | **886, 0, 0** |

`dotnet build-server shutdown` after each build and test run.

## 7. For the application builder (an application on 0.9.4)

**What this version changes by itself** (the documents as they are):

1. **API: no signature changed.** `XmResolver.Advances(em, null, slice, viewerIsActor: false)`
   is true for every slice again, and `LastAdvancing` for a null viewer returns a person's slice
   again. Item 14 of X2's list is reversed: a test that asserts false, or null, there turns
   back.
2. **No pinned surface turns.** All 39 moments of a two-round game resolve to the same surface
   as under 0.9.4, for the viewer without a persona and for the two personas. A test that pins
   *which slice* last advanced a stranger at a started game (null under 0.9.4) now gets the
   start, "next", or the reveal.
3. **Lint output: unchanged.** No rule was added or changed.
4. **`xm resolve`**: JSON byte-identical. Text: for `--persona none` a line
   `after <a person's slice> (a person's: it does not move a viewer without a persona)` is
   `after <slice> (another role's: it moves her): <Surface>` again. One line in
   `mer-eller-mindre`, none in the other two.

**What the two decisions change when the application applies them.** The diff to copy is
`tests/Xmlang.Tests/fixtures/games-decided/` against `specs/`.

5. **Event Models**: two initiator lines and two `hostPlayerId: Guid` props per spec. Without
   the props the spec does not lint (`em-actor-identity`), so it does not build (`EM0002`). The
   six events get a generated property, and the six bodies stamp it, as the start's body does.
6. **Experience Models**: delete `for: [Spelare]` on `RundresultatSpelare`. Pinned lint counts:
   BlindBudet and Tänk Till Tusen go from "0 errors, 2 warnings, 1 info" to "0, 0, 2", Mer eller
   Mindre from "0, 2, 2" to "0, 0, 3".
7. **The host is rendered "next" and "end"** by the resolver (`withheld` becomes `rendered` on
   `RundresultatVärd`). Whatever exception or pin the application keeps for the host's two
   buttons can go: the six pinned situations of its conformance test are the candidates.
8. **The stranger at the round results**: the resolver answers `RundresultatSpelare`, which is
   what the application draws. The three pinned disagreements of K8 2.4 become agreements, and
   "the next round" stays an agreement (under 0.9.4 it would have become a new disagreement:
   the resolver would have kept her on the results).
9. **The test harness** (`PlayedGame.cs:245`, `act.Who == viewer`): record "next" and "end" as
   the host's acts. Recorded as nobody's, the host is resolved to `RundresultatVärd` after her
   own "next".
10. **The todo lists** (section 8, item 2): after decision 1 every viewer has three default
    surfaces that hold `Todo / Auction progress` (`Todo / Game progress`). Delete the todo list
    from the spec (43, 49 and 45 lines), or decide who reads it.
11. **A rename worth a line**: `RundresultatSpelare` is for everyone now. `Rundresultat` would
    be honest (K8 said so), and its footer "Väntar på att värden går vidare…" is true for a
    watcher too.

## 8. What the documents cannot express, and what surprised me

1. **"The host sends it" is not six lines.** The dialect demands that an event of a person's
   slice says who acted, so decision 1 is twelve lines of specification and six bodies of C#.
   That is the dialect working: the decision changed who is accountable for the event, and the
   event must say so.
2. **A processor's todo list outlives its processor.** `Todo / Auction progress` was an
   automation's input, and the Defaults owe an automation's input to nobody. With the two
   automations gone it is a view that no surface composes and no automation reads, and the
   Defaults owe it to everybody: three default surfaces (`📋 Auction Progress`, `✍️ Next Lot`,
   `✍️ End Auction`), for every viewer, in every position. No lint rule speaks; `em lint` is
   `OK` and `xm lint` has no warning. I left it in the fixtures, because the brief says to
   apply the decisions exactly, and pinned it in a test so that it is seen. The remedy,
   measured on a scratch copy: delete the view slice and the two steps before each of the two
   initiators (43, 49 and 45 lines); then `em lint` is `OK`, `xm lint` is unchanged, no default
   surface is left, and all 117 answers (39 moments, three viewers) are the same. A lint rule
   "a view in the `Todo /` lane that no automation reads" would have caught it, but a lane is
   canvas grouping and nothing else, so the rule would have to be "a view no surface composes
   and no automation reads": an info, and the owner's call.
3. **The guard reports the innocent too.** `xm-self-without-for` now fires on
   `RundresultatSpelare` in all three documents (it composes `Round scores` with `self:`, and
   it is for everyone). There it is harmless: the view marks a row she need not have. On the
   decided documents the rule has four findings and none is a fault. It cannot tell "your bid
   is placed" from "your row, if you have one": that is in the copy, not in the model. A
   reader can, and the finding is an info for that reason. If the noise grows, the honest fix
   is a second spelling of `self` (a mark, as against an address), not a cleverer rule.
4. **The clause was already dead when it shipped.** On the documents as they are rule A and
   rule B give the same surface at every moment. The fault was fixed by the document, and the
   clause never had a moment of its own. It took a change of the Event Model nobody connected
   with it (an automation's job given to a person) to show that it was not harmless either.
5. **Who advanced her is not what she sees.** The table has no moment where "a player answered"
   should move her, and under rule B a player's answer advances her at every one of them. What
   keeps her on the card is the second half of the sentence: the event's view must be composed
   in her cell. The rule is two filters, and this morning's fault was repaired at the wrong
   one.
6. **Nothing checks the initiator's origin.** `/Round scores` is free text: `xm-origin-mismatch`
   speaks only when the origin is the name of a surface, and here it is the name of a view. The
   documents cannot say "the host sends this from the surface that composes `Round scores`" in
   a way a tool holds; the Experience Model says it by composing the command on
   `RundresultatVärd`, and the role clause holds that.
7. **The host's cell has two surfaces for one view now.** `RundresultatVärd` and
   `RundresultatSpelare` both compose `Round scores` and both apply to `Värd`. She is on her
   own because it renders her a command taken there. With decision 2 alone (the commands still
   an automation's) only document order would have decided. The two decisions hold each other
   up.
8. **Mer eller Mindre is right by document order.** After the start and after "next" two
   surfaces of her cell compose the card (`Riktningsfråga` and `Skillnadsfråga`, both for
   nobody in particular); neither renders her a command, and the first in the document wins.
   The personas are in the same tie and get the same answer, so it is no clause of hers. It is
   a fact of that document an author should know before reordering surfaces.
9. **Stale prose in the decided documents.** The comments of the six slices still describe a
   processor ("Fires when Auction progress shows hasNextLot"), and finding 3 in the head of each
   Experience Model still says the two commands are the system's. I applied the decisions and
   did not rewrite the application's prose.

## What I could not do

- **Run the application against this build.** Its repository is read-only for me and nothing is
  packed. Section 7 is read off its documents and off X2, K6 and K8, not compiled.
- **Decide for the owner**: whether the todo lists go (item 2), the rename (section 7, item 11).

## For the article

A rule written for one viewer lasted nine hours. It was added to keep a stranger off a screen
that said "your bid is placed", and it was withdrawn when the owner let a person press "next":
under it the stranger sat on the last round's results while the table played on, in 9 of 39
moments of three games, and at none of the 39 had it ever been the thing that kept her off the
waiting screen. The document's own `for:` had done that. What remains is the rule everybody
already had, one sentence shorter in the specification and one condition shorter in the code:
an event advances every viewer but a peer, and whoever has no part in the game follows the
game.
