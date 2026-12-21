---
title: "emlang decider dialect 1.1.0 (forked from upstream emlang spec v1.0.0)"
description: "The delta between this repository's emlang and the upstream spec: the s: state element, actor/automation/translator initiators, the decider rules, the declared lifecycle, typed props, invariants with a predicate in the spec, and the lint rules"
created: 2026-09-14
last published: 2026-09-16
release: emlang-v0.5.0
tags: [spec, emlang, event-modeling, decider, dcb]
---
# emlang decider dialect

This repository implements an **opinionated dialect** of [emlang v1.0.0](https://github.com/emlang-project/spec): an Event Model DSL for **Vertical Slice Architecture × Decider × Dynamic Consistency Boundaries**. Everything upstream says holds unless a section below says otherwise. The dialect forks the grammar; upstream tools do not read dialect files and no export is offered. The rationale, evidence and rejected alternatives of the parts decided before December 2026 are in the accepted RFCs under [rfcs/](rfcs/): [emlang-0002](rfcs/emlang-0002-decider-profile.md) (state element, decider rules), [emlang-0003](rfcs/emlang-0003-trigger-origin.md) (initiator sets, naming), [emlang-0004](rfcs/emlang-0004-lints.md) (lint appendix), [emlang-0005](rfcs/emlang-0005-initiators.md) (initiators). The RFCs are history; where an RFC and this text disagree, this text is the language.

The reference implementation is `src/emlang`. One piece of code reads the YAML: `Emlang.Linting.EmAst`, the line-aware parser. Everything else works on the tree it gives: `Linter` with its three analyses (`TypeAnalysis`, `LifecycleAnalysis`, `InvariantAnalysis`), `EmFormatter`, `EmMatrix`, the `em` CLI, and `EmSpec` (through `EmParser`), the same document as data, which [xmlang](xmlang-spec.md) resolves against and an application's generator emits from. The type grammar is `EmTypeSyntax`; the predicate language is `Emlang.Predicates` (parser, checker, the tree an emitter walks, and `PredicateExercise`); the one reader of test values is `EmValues`. For a target, `EmSpec` also says which decision model a slice is of (`ModelOf`), gives the typed props of a step as it is written (`FieldsOf`) and the `types:` in an order that can be emitted from the top (`EmTypes.EmitOrder`), and answers a cell of the matrix as taken, refused or not declared (`EmLifecycle.Answer`). Code generation from a model is not part of the dialect or this repository; each application carries its own generator against its own conventions. What a generator derives from the lifecycle is stated below, because the keys are defined by it.

**What changed on 2026-12-20.** The lifecycle of a decision model is declared: four keys (`absent:`, `during:`, `otherwise:`, `enters:`) say in which positions a command is taken, what answers elsewhere and which phase an event leads to; nine lint rules hold the declaration and the scenarios to each other; `em matrix` prints the result. `em-phase-transition-uncovered` is retired: the cells it counted are closed by declaration. The fold rules of "Decision models", 5 now reach every decision test (the linter used to stop looking at a test once it broke `em-given-not-one-state`). The element table below is what the parser reads.

Later the same day the props became **typed** and the state element took **invariants**. A prop in `steps` is one annotation in a closed grammar; enums and records are declared once, in a root `types:` section; a parenthesized note after a type (`GamePhase (lobby|started)`, `byte (0-100)`) is no longer read, and the phase enum is named on the prop and declared in `types:`. An invariant is a sentence with a predicate, written on the state element in a small total language. Twelve lint rules came with them.

**What changed on 2026-12-21**, after two applications of all that (a generator with random histories, and a Lean target). The `x:` steps of a slice are the type of its body, so a lifecycle rejection is no step (`em-lifecycle-rejection-as-step`; "The lifecycle", rule 7). "Exercised" is defined, followed inward, and a conjunction no state can exercise is a warning (`em-invariant-never-exercised`). A sentence is a name: two that would be one generated member are refused. The `phase` prop takes no default. A derived prop may name its parameters (`Guid playerId -> int`). `minted` is written down, and what a value in a test IS has one reader, which the linter and every target share.

## A document

A document is a YAML mapping with two keys: `slices:` (upstream) and `types:` (the dialect, see "Types"). Either may be missing; any other key at the root is a parse error.

## Elements

Upstream defines five element kinds. The dialect defines **eight**:

| Kind                    | short   | medium | long          | Where                    |
| ----------------------- | ------- | ------ | ------------- | ------------------------ |
| Actor (initiator)       | `a:`    |        | `actor:`      | `steps`                  |
| Automation (initiator)  | `auto:` |        | `automation:` | `steps`                  |
| Translator (initiator)  | `t:`    |        | `translator:` | `steps`                  |
| Command                 | `c:`    | `cmd:` | `command:`    | `steps`, `when`          |
| Event                   | `e:`    | `evt:` | `event:`      | `steps`, `given`, `then` |
| Rejection               | `x:`    | `rej:` | `rejection:`  | `steps`, `then`          |
| View                    | `v:`    |        | `view:`       | `steps`, `given`, `then` |
| **State**               | `s:`    | `st:`  | `state:`      | `steps`, `given`, `then` |

- These twenty keys are the whole vocabulary. Upstream's `trg:`/`trigger:` and `err:`/`exception:` are not read: an element written with one of them is a parse error (`unknown key`), as is any key the tables of this text do not name.
- An **actor** names a role that decides on a screen; an **automation** names a processor that decides from a view; a **translator** names an outside system whose event is translated into a command here. Together they are a slice's **initiators**. Leading emoji in a swimlane are decoration and carry no meaning; tools MUST NOT read the kind from them.
- A **rejection** is a named refusal of a command: the outcome of a decision is its events, or exactly one rejection.
- A **state** names one decision model (see below). A **view** is a read model and never a decision model; the swimlane text `State` carries no meaning on a view.
- Beside its kind key an element MAY carry `props:`; in `steps`, the lifecycle keys `absent:`, `during:`, `otherwise:` and `enters:` (see "The lifecycle"); and, on a state element in `steps`, `derived:` and `invariants:` (see "Invariants"). A kind in a test section the table does not allow is a parse error.
- In `steps` a prop is a type (see "Types"). In a test a prop is a value.

## Swimlanes and names

- The swimlane of an element is the text before the **first** `/`; the remainder is the element's name. A name MUST NOT contain `/`.
- A swimlane is canvas grouping and nothing else: it names no stream, no consistency boundary and no owner.
- An initiator keeps the `Role /Origin` form: the swimlane is the role or processor, the remainder is the origin (free text; its resolution against a surface is xmlang's `xm-origin-mismatch`).

## Initiators

- A slice MAY contain more than one initiator. Each denotes one legal initiator of the slice's first command; the set is that command's **initiator set**. Two initiators with the same role and different origins are two initiators.
- Every initiator MUST precede the first command of its slice (`em-initiator-after-command`, warning).
- An initiator set says who may issue the command and nothing about who issued it in a scenario; the acting party is a prop on the event (`em-actor-identity`).
- A slice with more than one command is outside the dialect's rules; its initiators attach to the first command, and an event belongs to the command it follows.

## Decision models

1. **The state element is a decision model.** Its name is the model's name; a swimlane MAY be written and carries no meaning. Its `props` declare the folded state, typed; in a test it carries only the props that test reads or pins. Its **identity props** are the props whose declared name ends in `Id` or `Ids`; they are the model's **tags**. Two state elements with the same name in one document denote the same model; the occurrence in `steps` with the most props declares it.
2. **Fold tests define the query.** A fold test is a test without `when` whose `given` holds at least one event and whose `then` is exactly one state (`em-fold-shape`, error, on an empty `given`, a non-event in `given`, or more than one element in `then`). A model's query is the union of the event types in the `given` of every fold test whose `then` is that state, tagged by the state's identity props. Nothing about the query is declared outside the fold tests.
3. **Append condition.** A decision's events MUST NOT be appended if any event matching the model's query was appended after the position at which the decision's state was read.
4. **Given: exactly one explicit state.** A test with a non-empty `when` is a decision test; its `given` MUST hold exactly one state, MAY hold non-state views the automation reads, and MUST NOT hold events or a second state (`em-given-not-one-state`, error). A state with no `props` is the **empty state**: the query matched no events; it needs no fold test. `given: []` appears nowhere in the dialect; "initial state" is not a concept.
5. **Fold by reference, closed model.** Every event type in a decision test's `then` MUST appear in the `given` of a fold test whose `then` is the given state (`em-then-outside-query`, error). Every folded event type MUST declare, in `steps`, at least one identity prop of the state (`em-fold-untagged-event`, error). Every non-empty given state MUST be the `then` of a fold test (`em-state-without-fold`, error). Every `phase` value pinned on a given state MUST be pinned by a fold test of that state (`em-state-phase-without-fold`, error). These hold for every decision test, also one that breaks rule 4: each state such a test gives is held to the last two, and a test that gives exactly one state (with or without a stray event beside it) is held to the first. Document order carries no meaning.
6. **Todo givens.** A decision test giving a view SHOULD also give the state of the model the command validates against (`em-given-todo`, warning).
7. **Phase per decision model.** A state MAY carry a prop `phase`; it MUST then be typed as an enum declared in the root `types:` section (`phase: AuctionPhase`, with `AuctionPhase: lobby | started | ended` in `types:`). Phase values are namespaced by model; two models MAY declare the same bare value. They are the model's positions (see "The lifecycle"); xmlang's `during` consumes them per model.
8. **Actor identity.** Every event a slice with an actor produces carries exactly one actor prop (`em-actor-identity`, error): `<verb>By` (the participle of the event's name: `InvoiceApproved` → `approvedBy`) or `<role>Id` (lowercased, starts with a normalized role of the slice's actors, ends with `id`: `BidPlaced` → `playerId`, `AuctionOpened` → `hostPlayerId`). Role normalization: strip leading non-letter/digit characters, trim, lowercase. Events of slices without an actor are exempt; a `<role>Id` there names a subject, not an actor.
9. **Inherited rules.** A slice whose `steps` contain no command (a Decision Model or projection slice) is exempt from `slice-missing-event`. Upstream's documented `test-missing-command` is not implemented: fold and projection tests have no `when` by construction.

## The lifecycle

**Examples say what can happen. Declarations say what must never happen.** A scenario shows that something exists and what it looks like. It cannot say "never in any other phase" without listing every other phase, and a document that only has scenarios leaves every cell no scenario looks at to whoever writes the body. So the lifecycle is declared: which command is taken in which position, and which phase an event leads to.

### Positions

A decision model is, at any point of its history, in exactly one **position**:

- `absent`: its query has matched no event (the empty state of "Decision models", 4).
- If its state element has a `phase` prop: one case of the enum that types it (`lobby`, `started`, ...).
- If its state element has no `phase` prop: `present`.

`absent` and `present` are reserved words and MUST NOT be phase values.

A state given in a decision test is in the position it shows: `absent` when it has no props; in a model with phases the value of its `phase` prop; in a model without phases `present`. A state of a model with phases that has props and pins no declared phase is somewhere other than `absent`, and that is all a tool may conclude from it: it counts for no position.

### Four keys

Each is a sibling of `props:` on the element it belongs to, in `steps` only, never in a test. It MAY stand before or after `props:`.

| Key          | On                | Value                                | Meaning                                                                                                                              |
| ------------ | ----------------- | ------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------ |
| `absent:`    | the state element | one rejection name                   | What a command answers when the model is absent and the command is not taken there                                                   |
| `during:`    | a command         | one position, or a list of positions | The positions in which the command is taken. Everywhere else it is refused before its body runs                                      |
| `otherwise:` | a command         | one rejection name, or a mapping from position to rejection name | What the command answers in a position where it is not taken, other than `absent`: the one name everywhere, or the name the mapping gives for that position |
| `enters:`    | an event          | one phase, or a list of phases       | The phase the model is in after the event. A list means "one of these, the body says which". No `enters`: the phase stays as it is |

```yaml
types:
  AuctionPhase: lobby | started | ended
slices:
  Open Auction:
    steps:
      - a: host /Auction catalog
      - c: OpenAuction
        props: { hostName: string, packId: string }
        during: absent
        otherwise: AuctionAlreadyExists
      - x: AuctionPackNotFound
      - e: Game / AuctionOpened
        props: { gameId: Guid, hostPlayerId: Guid }
        enters: lobby
  Start Auction:
    steps:
      - a: host /Auction lobby
      - c: StartAuction
        props: { gameId: Guid }
        during: lobby
        otherwise: AuctionAlreadyStarted
      - x: NotEnoughPlayers
      - e: Game / AuctionStarted
        props: { gameId: Guid, hostPlayerId: Guid, firstLotIndex: int }
        enters: started
  Place Bid:
    steps:
      - c: PlaceBid
        during: started
        otherwise: { lobby: AuctionNotStarted, ended: AuctionAlreadyEnded }   # too early is not too late
      - e: Game / BidPlaced
  Place On Hold:
    steps:
      - c: HoldInvoice
        during: [submitted, approved]
        otherwise: InvoiceNotHoldable
      - e: Invoice / InvoiceHeld
        enters: onHold
  Release Hold:
    steps:
      - c: ReleaseHold
        during: onHold
        otherwise: InvoiceNotOnHold
      - e: Invoice / HoldReleased
        enters: [submitted, approved]     # back to where it was held from; the body picks
  Decision Model:
    steps:
      - s: Game
        absent: AuctionNotFound
        props:
          phase: AuctionPhase
```

### Rules

1. **Which model.** A command is of the decision model its decision tests give ("Decision models", 4: a decision test gives exactly one state). All decision tests of one command MUST give the same state name. An event is of the model of the command it follows in its slice; an event that stands before the slice's command is an input of the slice and is not written there. An event that declares `enters:` MUST be written by commands of one model.
2. **`during` is required** on every command whose model has a `phase` prop. On a command of a model without phases it is optional and defaults to `present`.
3. **`otherwise` is required** unless `during` lists every position of the model other than `absent`. Written as one name, it answers in every position where the command is not taken, other than `absent`. Written as a mapping, it answers position by position, because one name cannot tell too early from too late: its keys are positions of the model other than `absent`, every position where the command is not taken MUST be a key, and a position where the command is taken MUST NOT be one. A list (`otherwise: [X]`) is neither a name nor a mapping.
4. **`absent:` is required** on a state element if any command of that model is not taken in `absent`.
5. **Closed world.** A command is taken in exactly the positions its `during` lists. Nothing else is implied by scenarios, by rejections listed in the slice, or by comments.
6. **Lifecycle rejections mean the lifecycle refused.** The rejections a command names in `otherwise:` (the one name, or every value of the mapping), and the one its model names in `absent:`, are returned by the guard (see "What a generator derives") and by nothing else: a body MUST NOT return them, and a scenario MUST NOT expect them in a position where the command is taken. Two commands MAY name the same rejection.
7. **Declared by naming, and by nothing else.** A rejection named in `absent:` or `otherwise:` is declared by that. The `x:` steps of a slice are the rejections the body of its command may answer, and the events after the command are the events it may write: **the slice is the type of the body**, in whatever a generator emits (see "What a generator derives"). So a rejection the lifecycle answers a command with, the `absent:` of its model or a name of its own `otherwise:`, MUST NOT be an `x:` step of that command's slice (`em-lifecycle-rejection-as-step`, error): the step would make it a case of the body's type, and rule 6 says the body never returns it. A scenario of a refused position still names it in its `then`. A rejection that only another command's `otherwise:` names, or another model's `absent:`, MAY be a step: there a body answers it (`SupplierNotFound`, from the body that drafts an invoice for a supplier that does not exist).
8. **Scenarios stay examples.** A scenario of a refused position MAY be written; it MUST expect exactly the rejection declared for that position. A refused cell needs no scenario. Every position in a command's `during` needs a success scenario.
9. **A history starts in a phase.** A command of a model with phases that is taken in `absent` MUST write an event that declares `enters:`: "the phase stays as it is" has no phase to stay in.
10. **One declaration.** An element written in `steps` more than once (an event two commands write) MAY repeat a key; the values MUST agree.

### Histories

The declaration says which histories a model can have, and the linter walks them.

- **A step** is one command taken in the position the history has reached, and the events it writes. What a command writes in one step is the event list of one of its success scenarios (without a success scenario: the events after it in its slice); a run of one event type MAY be longer or shorter than the scenario shows (`RoundScored` once per player). The events of one step move the position together: the command is not asked again between them.
- **A fold test's `given` is a history of its model** and MUST be producible: starting in `absent`, it splits into steps of commands of the model, each taken in the position reached (`em-fold-unproducible`, error). Events written only by commands of other models are no step of this model and are passed over. An event no command writes cannot be produced.
- **The phase a fold test pins** MUST be one its events lead to: the `enters:` of the last event in its `given` that declares one (`em-fold-contradicts-lifecycle`, error).
- **Reachable.** A position is reached from another when a command taken there writes an event that enters it (in a model without phases: when a command taken in `absent` writes an event at all). Every position MUST be reached from `absent` (`em-phase-unreachable`, error).
- **Terminal.** A phase in which no command is taken is terminal. From a phase in which a command is taken, a terminal phase SHOULD be reachable (`em-phase-no-way-out`, warning). A model without phases has no terminal position and is not held to this.

### What a generator derives

Generators are per application. For a model with state type `S`, phase enum `P` and a sentinel member for `absent`, the declaration determines:

- **Guards.** In the generated `Decide`, each command is dispatched on the position first: taken positions call the hand-written body; `absent` returns the model's `absent:` rejection; every other position returns the rejection the command's `otherwise:` names for it. The order is fixed: absent, then the phase, then the body. The dispatch lists every enum member; no default arm.
- **Phase folding.** In the generated `Evolve`, an event with a single `enters:` value is folded by the hand-written body and then given that phase. An event with a list is folded by the body, which picks; a generated test of random histories asserts that the phase after is one of the list. An event with no `enters:` cannot move the phase, by construction: the generated `Evolve` pins its phase to the phase before it, whatever the body does.
- **Vocabulary.** Rejections declared by naming are part of the generated rejection union.
- **The type of a body.** A decide body returns the rejections listed as `x:` steps of its slice, or events that follow its command in the slice, and nothing else. A generator says so in the body's return type and the guard widens it to the model's; rule 6 then holds by type.
- The hand-written bodies lose every guard on `absent` and on the phase, and every phase assignment the generator makes.

Guards on data ("is the bidder a player", "is there a next lot"), the order of a body's own guards, and what an event does to the rest of the state are not part of the lifecycle.

### The matrix

`em matrix <file>` prints, for each decision model, every command against every position: `taken`, with the number of success scenarios that show it, or the rejection that answers there by declaration (one per position where `otherwise:` is a mapping), with the number of scenarios that show that refusal when there are any. A `?` is a cell the document does not declare; what follows it is only what scenarios show.

```text
Game
  command   | absent           | lobby                | started
  ----------+------------------+----------------------+-----------------------
  OpenLobby | taken (1)        | LobbyAlreadyOpen (1) | LobbyAlreadyOpen (1)
  StartGame | GameNotFound (1) | taken (1)            | GameAlreadyStarted (1)
  2 commands x 3 positions = 6 cells: 2 taken, 4 refused, 0 not declared; 6 have a scenario, 0 have none
```

## Types

**A prop in `steps` is typed.** Its value is one annotation in a closed grammar and nothing else: no free text follows a type, and prose goes in a YAML comment. A prop in a test is a value, never a type. A type is the document's own: what it becomes in C#, in Lean or anywhere else is a generator's convention, and the dialect says nothing about it.

### The grammar

```text
prop      ::= type [ "=" literal ] [ "(@param)" ]
type      ::= simple                          exactly one value
            | simple "?"                      none, or one value
            | simple "[]"                     an ordered list
            | "map<" key "," simple ">"       keyed; one entry per key; keeps insertion order
simple    ::= scalar [ range ] | Name
scalar    ::= "bool" | "int" | "byte" | "decimal" | "string" | "Guid" | "DateTimeOffset" | "DateOnly"
range     ::= "(" [ number ] ".." [ number ] ")"     inclusive; an end may be left open
key       ::= "Guid" | "string" | "int" | Name       a Name here is an enum
literal   ::= number | "true" | "false" | quoted-string | enum-case | "none" | "[]" | "{}"
number    ::= [ "-" ] digits [ "." digits ]
Name      ::= a PascalCase identifier declared in the root `types:` section
```

- **Four shapes, one level deep**: `T`, `T?`, `T[]`, `map<K, T>`. A list of lists, an optional list or a map of lists is written by naming a record. That is a rule, not a gap.
- A **range** stands on `int`, `byte` or `decimal` and belongs to the scalar: `int (0..100)?`, `decimal (0..)[]`. What it means depends on where the type stands (see "Ranges").
- `(@param)` is the one note the grammar keeps: it marks a projection argument on a view prop and stands last (see "Projection arguments").
- An annotation that is not in the grammar is `em-type-malformed`, and the message says where the thing goes instead: a parenthesized enum note in `types:`, a range with two dots, a C# generic as `T[]` or `map<K, T>`, prose in a comment. A `Name` that `types:` does not declare is `em-type-unknown`.
- YAML: a type that holds `[`, `{` or `,` cannot sit unquoted in a flow mapping (`props: { names: string[] }`), and one that ends in `?` just before the closing brace (`{ dueDate: DateOnly? }`) is read by some YAML parsers as a key marker. Write such props in block style, one a line; nothing then needs quotes, also not `bids: map<Guid, decimal (0..)> = {}`. `em fmt` writes block style.

### The root `types:` section

Enums and records are declared once, at the root, beside `slices:`. A definition used by several elements has no single element to live on, and document order carries no meaning, so "on the element that introduces it" would need a notion of first that the dialect refuses.

```text
types     ::= { Name ":" ( enum | record ) }
enum      ::= case { "|" case }               a YAML scalar:    lobby | started | ended
record    ::= { field ":" prop }              a YAML mapping, in field order
```

- An **enum** is its cases in the order written. The phase enum of a decision model is declared here like any other.
- A **record** is its fields in the order written; the order is part of the declaration (a generator may emit it positionally). A field is a prop: a type, and optionally a default.
- A `Name` is a PascalCase identifier that is no scalar. A case and a field are identifiers (letters of any alphabet, digits, `_`) and MUST NOT be a word the grammars reserve: `true`, `false`, `none`, `all`, `any`, `in`, `where`, `is`, `not`, `and`, `or`, `implies`, `count`.
- A record MAY name a record or an enum declared after it.
- A declared type that no prop reaches (directly, through a record, or through the type of a derived prop) is `em-type-unused` (warning).
- A `map<>` belongs to the folded state. One that is reachable from a command, an event or a view, directly or through a record, is `em-type-map-on-wire` (error): what travels stays flat, a list of records that carry the key.

```yaml
types:
  AuctionPhase: lobby | started | ended
  Player: { playerId: Guid, name: string, isHost: bool }
  Lot: { description: string, trueWorth: decimal, unit: string }
  ScoreboardEntry: { playerId: Guid, playerName: string, totalScore: int }
  LotRound:
    lot: Lot
    bids: map<Guid, decimal (0..)> = {}
    trueWorth: decimal? = none
    winnerIds: Guid[] = []
    pricePaid: decimal? = none
    profits: map<Guid, int (0..100)> = {}
    resolved: bool = false

slices:
  Open Auction:
    - c: OpenAuction
      props:
        hostName: string
        packId: string
        roundCount: int (4..21)
    - e: Game / AuctionOpened
      props:
        gameId: Guid
        hostPlayerId: Guid
        lots: Lot[]
  Decision Model:
    - s: Game
      props:
        gameId: Guid
        phase: AuctionPhase
        hostPlayerId: Guid
        players: Player[]
        currentLotIndex: int = -1
        lots: LotRound[]
        finalScoreboard: ScoreboardEntry[]
        winnerIds: Guid[]
```

### Defaults and the empty state

A default is written `= literal` after the type, on a state prop or on a record field. On a command, an event or a view it means nothing and is `em-type-default`.

- On a **record field**, no default means the field must be given. Nothing is implied: an optional field without a default has to be passed.
- On a **state element**, a prop without a default takes the zero value of its type. "Decision models", 4 requires the empty state to exist; this says what it holds. Only a start that is not zero is written: `currentLotIndex: int = -1`.

<!-- types:zero -->
| Type | Zero value |
| --- | --- |
| `bool` | `false` |
| `int` | `0` |
| `byte` | `0` |
| `decimal` | `0` |
| `string` | `""` |
| `Guid` | the zero of the scalar; it has no literal |
| `DateTimeOffset` | the zero of the scalar; it has no literal |
| `DateOnly` | the zero of the scalar; it has no literal |
| `T?` | `none` |
| `T[]` | `[]` |
| `map<K, T>` | `{}` |
| `Name` | an enum: its first case. A record: none, so a state prop of a record type is written `Name?` |
<!-- /types -->

A default MUST be a value of its type: a number within the range, a case of the enum, `none` only for an optional, `[]` only for a list, `{}` only for a map (`em-type-default`, error). The same rule refuses a range on a scalar that is no number, a range whose lower end is above its upper end, and a state prop of a record type that is not optional. While a model is absent its `phase` has no value at all: the position is `absent`, and no enum case stands for it. So the `phase` prop of a state element takes no default (`em-type-default`): the phase a history starts in is the `enters:` of its first event ("The lifecycle", rule 9), and a default would be a second, different start.

### Ranges

A range means two different things by where it stands, and the difference is the principle of the lifecycle in small.

| Stands on | Means |
| --- | --- |
| a command prop (`roundCount: int (4..21)`) | The **domain** the business expects. A command is untrusted input: a value outside it can arrive, and the body answers with a rejection. A scenario may show exactly that |
| an event prop, a state prop, a view prop, or a field of a record they hold (`profits: map<Guid, int (0..100)>`) | A **law**: no accepted decision emits or folds a value outside it. A test that pins such a value is wrong (`em-test-value-type`) |

A range is the cheapest declaration of what must never happen: "a profit is within 0 and 100" and "no bid is negative" need no predicate.

### Values in tests

A prop in a test is checked against the type its element declares in `steps`, as far as the document alone can say.

- A prop the element does not declare has no type to be checked against (`em-test-prop-undeclared`, error). An element no step declares is not checked.
- **Checked** (`em-test-value-type`, error): `null` only on an optional; a number on a number, whole on `int` and `byte`, within `byte`, and within the range where the range is a law; `true` and `false` on `bool`; a case of the enum on an enum (an enum prop takes nothing else: it has no fixtures); a date `yyyy-MM-dd` on `DateOnly` and a date and time with its offset on `DateTimeOffset`; a sequence on a list, item by item; a mapping on a record, field by field, or on a map, entry by entry. Anything is a `string`.
- **Not checked, because it cannot be**: a bare word that is no literal names a fixture of the application (`hostPlayerId: martinId`, `lines: [line1]`, `supplierId: unknown`). Whether the fixture exists, what type it has and what it holds are in the application's test code, not in the document. A quoted scalar is never a fixture name.
- **`minted` pins presence.** In a `then`, the bare word `minted` says that the prop has a value the test does not name: an id the decision mints, a time the context gives (`invoiceId: minted`). A target asserts that the value is there, and not what it is. It is read so whatever the type of the prop, except on an enum, which takes a case and nothing else; quoted, it is the text. In a `given` or a `when` it is a bare word like any other.
- **One reading.** What a value IS follows from the type of its prop and from nothing else: a text, a number, `true` or `false`, a case, none (a YAML null on an optional), a Guid, a day, an instant, the pin of presence, the name of a fixture, and a list, a record or a map of those. The reference implementation holds one function for it (`EmValues.Read`; `EmSpec.Read` for a whole test element). The check above is that function, asked whether what it read is a value; a target renders what it read. Two targets therefore cannot read one scenario in two ways.

## Invariants

An invariant says what must hold of a decision model after every accepted decision, in every position it names. It is a sentence in the business's words with a **predicate in the document**: the oracle is written where the rule is, and not by whoever writes the body from it.

### Two keys on the state element

Both are siblings of `props:` on a state element in `steps`, and nowhere else (`em-invariant-malformed`).

| Key | Value | Meaning |
| --- | --- | --- |
| `invariants:` | a mapping from a sentence to an invariant | The model it speaks of is the element it sits on. The sentence is the name, as a test's name is: it becomes the name of whatever a generator emits and the line of a failure report |
| `holds:` (in an invariant) | one predicate, or a list of predicates | A list is a conjunction whose members are reported one by one |
| `during:` (in an invariant) | one position, or a list, never `absent` | Where it must hold. Without it: in every position but `absent`. The key and its values are the lifecycle's (`em-lifecycle-unknown` on a position the model does not have) |
| `derived:` | a mapping from a name to `T`, or to `T1, ..., Tn -> T` | A function of the state (and of arguments) whose body is hand-written and which a predicate may read. Parameters are positional and have types; each MAY be followed by its name (`totalScore: Guid playerId -> int`), all of them or none. Its name MUST NOT be the name of a prop |

The props an invariant reads are not declared: they are the free names of its predicate.

A parameter's name stands after its type, and not before it with a colon: `: ` ends a plain YAML scalar. A predicate passes arguments by position either way. The names are for the reader, and for a generator that declares the member a derived prop names: from types alone it cannot.

A sentence and a derived prop are **names**. What a generator makes of a name is its letters and digits, so two invariants of one model whose sentences have the same letters and digits, case ignored (`the deck is full.` and `The deck is full`), would be one member; they are refused (`em-invariant-malformed`), and so are two derived props, or a derived prop and a state prop, that differ only in case.

```yaml
types:
  AuctionPhase: lobby | started | ended
  Player: { playerId: Guid, name: string, isHost: bool }
  Lot: { description: string, trueWorth: decimal }
  LotRound:
    lot: Lot
    bids: map<Guid, decimal (0..)> = {}
    trueWorth: decimal? = none
    winnerIds: Guid[] = []
    resolved: bool = false

slices:
  Decision Model:
    - s: Game
      props:
        gameId: Guid
        phase: AuctionPhase
        hostPlayerId: Guid
        players: Player[]
        currentLotIndex: int = -1
        lots: LotRound[]
        winnerIds: Guid[]
      derived:
        totalScore: Guid -> int
      invariants:
        every bidder is a player:
          holds: all l in lots, all (p, _) in l.bids, any q in players, q.playerId == p
        the current lot is in the deck:
          during: started
          holds: 0 <= currentLotIndex < count(lots)
        the winners are the players with the best total:
          during: ended
          holds:
            - count(winnerIds) > 0
            - all w in winnerIds, any p in players, p.playerId == w
            - all p in players, (p.playerId in winnerIds) implies
              (all q in players, totalScore(p.playerId) >= totalScore(q.playerId))
```

### The predicate language

Sized by the predicates someone wanted to state about four models, and by nothing else.

```text
predicate   ::= disjunction [ "implies" predicate ]
disjunction ::= conjunction { "or" conjunction }
conjunction ::= unit { "and" unit }
unit        ::= "not" unit | quantifier | comparison
quantifier  ::= ( "all" | "any" ) binder "in" term [ "where" predicate ] "," predicate
binder      ::= name [ "at" name ]            an element of a list or of an optional; "at" binds its position
              | "(" name "," name ")"         the key and the value of a map entry; "_" ignores one
comparison  ::= term { relop term }           no relop: the term is a bool; a <= b < c is a conjunction
              | term [ "not" ] "in" term
              | term "is" ( "set" | "none" | "empty" )
relop       ::= "==" | "!=" | "<" | "<=" | ">" | ">="
term        ::= literal | path
              | "count" "(" term ")"
              | "count" "(" name "in" term "where" predicate ")"
              | "(" predicate ")"
path        ::= name [ "(" [ term { "," term } ] ")" ] { "." name }
literal     ::= integer | decimal-number | "true" | "false" | quoted-string | enum-case
```

- `implies` binds loosest and to the right; then `or`, then `and`, then `not`, which takes one comparison.
- A quantifier's body runs to the end of the predicate, or to the closing parenthesis it is in. A quantifier inside a `where` is written in parentheses.
- The separator of a quantifier is a comma, as in `∀ x ∈ xs, p`, and not a colon: a colon followed by a space ends a plain YAML scalar. As designed, a predicate is a plain scalar and may run over several lines.
- `all`, `any`, `in`, `where`, `is`, `not`, `and`, `or`, `implies`, `count`, `true` and `false` are reserved and never names. `at`, `set`, `none` and `empty` mean something in one place only and are names elsewhere.
- A string literal is in double quotes. A number is `-?digits[.digits]`.

The forms, on the model above:

<!-- predicates:ok -->
| Predicate | Says |
| --- | --- |
| `all l in lots, l.resolved` | Every element of a list. Over nothing, `all` is true |
| `any p in players, p.isHost` | Some element. Over nothing, `any` is false |
| `all l at i in lots where i < currentLotIndex, l.resolved` | `at` binds the position in a list; `where` keeps the elements the body is about |
| `all l in lots, all (p, b) in l.bids, b >= 0` | The entries of a map, key and value |
| `all l in lots, all (_, b) in l.bids, b <= l.lot.trueWorth` | `_` ignores the key; `x.f` reads a field of a record |
| `all l in lots, all w in l.trueWorth, w == l.lot.trueWorth` | An optional is entered as a list of none or one |
| `all l in lots, l.resolved implies l.trueWorth is set` | `is set` and `is none` ask an optional |
| `winnerIds is empty or phase == ended` | `is empty` asks a list or a map; an enum case is typed by the other side of its comparison |
| `count(lots) > 0` | The length of a list, the number of entries of a map |
| `count(p in players where p.isHost) == 1` | How many elements satisfy a condition |
| `hostPlayerId not in winnerIds or phase == ended` | `in` asks a list for an element |
| `all l in lots where l.resolved, all p in players, p.playerId in l.bids` | `in` asks a map for a key |
| `0 <= currentLotIndex < count(lots)` | A chain is the conjunction of its comparisons |
| `all p in players, totalScore(p.playerId) >= 0` | A derived prop, with the arguments it declares |
| `not (lots is empty) implies (any l in lots, not l.resolved) or phase == ended` | Parentheses, `not`, `implies` |
<!-- /predicates -->

### Typing

A predicate is checked against the typed props of its state element (`em-invariant-type`, error). The environment starts with the state's props and its derived props; a binder adds a name.

| Form | Rule |
| --- | --- |
| `p` | A state prop, a derived prop without parameters, or a bound name, with its declared type |
| `f(t1, ..., tn)` | A derived prop with parameters; the arguments are of the declared types |
| `x.f` | `x` is a record with a field `f`. Never an optional: it is entered first |
| `all x in t, ...` | `t : T[]` gives `x : T`; `t : T?` gives `x : T`; `x at i` only on a list, `i : int` |
| `all (k, v) in t, ...` | `t : map<K, T>` gives `k : K`, `v : T` |
| `a relop b` | Both sides of one type. `==` and `!=` on scalars and enums. The four orders on `int`, `byte`, `decimal` (mixed freely), `DateTimeOffset`, `DateOnly`. A range is no part of a type here |
| `a in t` | `t : T[]` and `a : T`; or `t : map<K, T>` and `a : K` |
| `t is set`, `t is none` | `t : T?` |
| `t is empty` | `t` is a list or a map |
| `count(t)` | `t` is a list or a map; the result is `int` |
| `count(x in t where w)` | `t` is a list; the result is `int` |
| an enum case | Typed by the other side of its comparison, by the collection of its `in`, or by the parameter it is passed for |
| a bare term as a predicate | A `bool` |

A binder takes a name of its own: it hides no prop and no outer binder.

### What a predicate means, and when it is checked

A predicate denotes a **total** function from a state to a bool: every form above is defined on every state. Quantifiers range over finite collections. There is no null: an optional is entered through a quantifier or asked `is set`. There is no failure, with one exception that is not the language's: a derived prop is hand-written and can throw.

The linter checks that a predicate is in the language and types. It does not evaluate one. Whether an invariant holds is the business of a test a generator emits: after every accepted decision of a history, on the state with all of that decision's events folded (not between two events of one decision), in the positions of `during:`, never in `absent`; and on the result of every fold test. Not on the given states of decision tests, which are partial by rule.

An invariant must have been **exercised**. One that held of every state of a run and was exercised by none has said nothing, and fails the run with the same standing as a broken one. Each member of a `holds:` list is counted on its own. A state in a position the invariant names exercises a predicate as this table says, followed inward:

| Form | A state exercises it when |
| --- | --- |
| `all x in t [where w], p` | some element of `t` (one that satisfies `w`) exercises `p`. Over an optional: it is set, and its value exercises `p` |
| `a implies b` | `a` is true and `b` is exercised |
| `a and b` | both sides are exercised, by the same state; in the body of a quantifier, by the same element |
| everything else: `any`, `or`, `not`, a comparison, `in`, `is`, a bool term | it is checked |

So "every bidder is a player" is not exercised by a lobby with a deck and no bid, and `(a implies b) and (not a implies c)` is exercised by no state at all: it is true wherever each half holds, and no state makes both premises true. It is written as two members of `holds:`, each exercised on its own. The linter says so where the text alone shows it (`em-invariant-never-exercised`, warning): a conjunction, at any depth the table reaches (the body of an `all`, a side of an `and`, the conclusion of an `implies`), that holds two implications whose premises are written as negations of each other: `p` and `not p`; a comparison and its complement (`i <= n` and `i > n`, also with the sides exchanged); `t is set` and `t is none`; `a in t` and `a not in t`. The check is syntactic and solves nothing (`x > 0` and `x < 0` are not found): the generated test stays the judge.

Three warnings keep an invariant honest in the document. That one is the first. One that reads no prop but `phase` is a statement about the lifecycle and belongs in `during:` and `enters:` (`em-invariant-only-phase`). A derived prop that no predicate reads is declared for nothing (`em-derived-unused`). An invariant that reads a derived prop is independent of the body in its logic and not in its vocabulary: the function it stands on is written by the author of the body, and a report should count such invariants.

### What the predicate language refuses

The language is small on purpose, and each of these was asked for. A predicate that reaches for one is `em-invariant-refused` (error), and the message gives the reason, not a parse error.

<!-- predicates:refused -->
| Asked for | What | Why not |
| --- | --- | --- |
| `lots[currentLotIndex].resolved` | Indexing | It is partial, and the first thing it does is throw on the states an invariant exists to catch: the index outside the list. A total language cannot have it; a partial one needs an answer for "undefined", and every answer (false, true, error) hides a different bug. Enter the list with a quantifier: `all l at i in lots where i == currentLotIndex, l.resolved` |
| `all l in lots, l.bids[hostPlayerId] >= 0` | Lookup | The same, for the key that is not there: `all l in lots, all (k, v) in l.bids where k == hostPlayerId, v >= 0` |
| `count(lots) * 100 >= totalScore(hostPlayerId)` | Arithmetic | A computation in a predicate is the body written a second time, in a second language with its own rounding: a third opinion, not an oracle |
| `sum(lots) >= 0` | Aggregates | The same. A function goes into a derived prop, where it has a name and one body |
| `all l in lots, l.trueWorth == l.lot.trueWorth` | An optional compared with a value | There is no null. `all l in lots, all w in l.trueWorth, w == l.lot.trueWorth` says "if there is one, it is this" and `any w in ...` says "there is one, and it is this": the comparison would have to pick |
| `lots == null` | Null | The same: `lots is empty`, `t is none` |
| `count(before.players) == count(players)` | The past | An invariant reads one state. If a rule is about what happened before, the state has to remember what the rule needs (who approved, on which total); then the rule is a plain predicate, and `decide` can enforce it too. A temporal operator would let an invariant say what the decider cannot check |
| `currentLotIndex < now` | The context | A predicate reads the state and nothing else: not the clock, not the acting user, not what a decision is given. A rule that needs them is a rule about a decision |
<!-- /predicates -->

Also refused: reading another model, named sub-predicates and `let`. **Decision laws**, a predicate over `before`, `command`, `events` and `after` that relates one decision's input to its output, are not built. They are this language with four roots (the checker takes named roots today, and the tree gives a call a receiver), and they wait until invariants are in use.

## Projection arguments: the `(@param)` note

A view prop whose value ends with the parenthesized note `(@param)` is a **projection argument**: an input the projection takes (`asOf: DateOnly (@param)`, `viewerId: Guid (@param)`), never projected data. The note MUST be the last thing in the annotation (`limit: int (1..50) (@param)`), MUST appear only on views in `steps`, and `@param` MUST NOT appear outside a note (`em-param-note-malformed`, warning). UI filters (what the user asked to see) are surface state and do not belong on an emlang view.

## Lint rules

Rule ids are lowercase hyphenated; dialect rules carry `em-`. Tools MAY let a document suppress a rule by id (`.emlang.yaml` `lint.ignore`). `em lint` exits non-zero when a finding is an error. Every rule reads one YAML document; document order carries no meaning.

| Rule | Severity | Meaning |
|---|---|---|
| `command-without-event` | warning | A command not followed by an event or rejection (upstream) |
| `orphan-rejection` | warning | A rejection without a preceding command (upstream's `orphan-exception`) |
| `slice-missing-event` | warning | A slice with a command and no event (upstream, command-less slices exempt) |
| `em-given-not-one-state` | error | A decision test gives anything but exactly one state, optionally with views |
| `em-fold-shape` | error | A fold with an empty or non-event `given`, or more than one element in `then` |
| `em-then-outside-query` | error | A decision emits an event type no fold of its state reads |
| `em-fold-untagged-event` | error | A folded event type declares none of the state's identity props |
| `em-state-without-fold` | error | A given state with props is the `then` of no fold |
| `em-state-phase-without-fold` | error | A given phase value no fold of that state pins |
| `em-given-todo` | warning | A decision test gives a view and no state |
| `em-initiator-after-command` | warning | An initiator follows the slice's command |
| `em-actor-identity` | error | An event in an actor-initiated slice with zero or several actor props |
| `em-view-prop-untraced` | warning | A declared view prop (bar `(@param)`) asserted by no projection test |
| `em-param-note-malformed` | warning | `@param` outside a note, a `(@param)` note that is not last, or one outside a view in `steps` |
| `em-lifecycle-missing` | error | A command of a model with phases has no `during`; `otherwise` is missing, or its mapping leaves out a position, where rule 3 needs an answer; `absent:` is missing where rule 4 needs it; a command taken in `absent` writes no event that declares `enters` (rule 9) |
| `em-lifecycle-unknown` | error | `during` or `enters` names a position the model does not have; `absent:` is not a single name; `otherwise:` is neither one name nor a mapping from position to name, or its mapping has a key that is no position of the model, that is `absent`, or that is a position where the command is taken; a lifecycle key sits on the wrong kind of element or inside a test; a key is written twice with different values; a `phase` prop is not typed as an enum of `types:`, or a phase value is `absent` or `present`; `during:` on an invariant names `absent` or a position the model does not have |
| `em-lifecycle-model` | error | The decision tests of one command give different state names; a command with a lifecycle key has no decision test to say which model it is of; an event with `enters` follows no command of a model, or commands of two models |
| `em-lifecycle-rejection-as-step` | error | An `x:` step of a slice names a rejection the lifecycle answers the slice's command with: the `absent:` of its model, or a name of its own `otherwise:`. The steps are what the body may answer, and the body never answers that |
| `em-scenario-contradicts-lifecycle` | error | A success scenario in a position outside `during`; a scenario in a refused position whose `then` is not exactly the rejection declared for that position; a scenario in a taken position whose `then` is the command's lifecycle rejection |
| `em-during-uncovered` | error | A position in a command's `during` with no success scenario |
| `em-fold-contradicts-lifecycle` | error | The `enters` of a fold test's events lead to one phase (or one of several), and the `then` state pins another |
| `em-fold-unproducible` | error | A fold test's event list cannot be produced: at some event no command that writes it is taken in the position the history has reached (the first one must be taken in `absent`), or no command writes it, or it is torn out of its command's step |
| `em-phase-unreachable` | error | A position no walk from `absent` reaches, following taken commands and the `enters` of their events |
| `em-phase-no-way-out` | warning | A phase in which some command is taken, and from which no terminal phase can be reached |
| `em-type-malformed` | error | A prop annotation in `steps`, a field in `types:` or an entry of `types:` is not in the type grammar |
| `em-type-unknown` | error | A `Name` in a type that `types:` does not declare |
| `em-type-default` | error | A default that is not a value of its type; a default on a command, an event or a view; a default on the `phase` prop of a state element; a range on a scalar that is no number, or with its lower end above its upper end; a state prop of a record type that is not optional |
| `em-type-map-on-wire` | error | A `map<>` reachable from a command, an event or a view, directly or through a record |
| `em-type-unused` | warning | A declared type no prop reaches |
| `em-test-value-type` | error | In a test, a value that is not a value of the type its element declares, as far as the document can say: a bare word that names a fixture is not judged |
| `em-test-prop-undeclared` | error | In a test, a prop its element does not declare in `steps` |
| `em-invariant-malformed` | error | A `holds:` that is not in the predicate grammar; an invariant without `holds:`, or with another key than `holds:` and `during:`; a name declared twice; two sentences with the same letters and digits, two derived props that differ only in case, or a derived prop and a state prop that do (each pair would be one generated member name); a derived prop whose type is not `T` or `T1, ..., Tn -> T` (parameters all named, or none), or whose name is a prop's; `invariants:` or `derived:` on anything but a state element in `steps` |
| `em-invariant-type` | error | A predicate that does not type: a name that is no prop, derived prop, field or bound name; a form applied to the wrong type; a derived prop called with the wrong arguments; an enum case nothing types |
| `em-invariant-refused` | error | A predicate that asks for what the language refuses on purpose: indexing or lookup, arithmetic or an aggregate, null or an optional compared with a value, the past, the context, `let` |
| `em-invariant-only-phase` | warning | An invariant whose predicates read no prop but `phase`, or none at all |
| `em-invariant-never-exercised` | warning | A conjunction in a `holds:` member holds two implications whose premises are written as negations of each other: it is true of every state and exercised by none. They are two members |
| `em-derived-unused` | warning | A derived prop no predicate reads |

Once a declaration of a model is unusable (an unknown position, an unreadable key, a command of no single model), the linter reports that and does not walk the model: `em-phase-unreachable`, `em-phase-no-way-out` and `em-fold-unproducible` are not derived from a declaration that is known to be wrong or incomplete. In the same way a prop whose annotation is not in the grammar is reported once, where it is declared: a test value pinned on it and a predicate that reads it are not blamed for it a second time. A YAML mapping cannot hold a key twice, so a type, a field, an invariant or a derived prop declared twice in one mapping is a parse error before any rule runs.

## The `em` CLI

- `em parse <file>` prints the structure a document parses to.
- `em lint <file>` prints every finding as `file:line:column: severity: message [rule]` and exits 1 if any is an error. `-c <config>` (or `EMLANG_CONFIG`, or `.emlang.yaml` in the working directory) names a config whose `lint.ignore` lists rule ids to drop.
- `em fmt <file>` renders the canonical form from the parsed document (comments are dropped): 2-space indent, the `types:` section first (entries and record fields in document order), the props of every element in the order written (a generator emits positional records from them, so the order is part of the declaration), test names sorted, kind keys in long or short style (`--keys`, or `fmt.keys` in the config), lifecycle keys kept on the side of `props:` they were written on, `derived:` and `invariants:` after them. A value is written as YAML that reads back as the same value: a list as a flow list, a mapping as a flow mapping, a quoted scalar quoted. `-w` writes in place.
- `em matrix <file>` prints the command-by-position matrix of each decision model.
- `em lean <file>` prints the document in the Lean notation a proof bench elaborates (`em_model`): the `types:` section, the slices with their steps, typed props and lifecycle keys as written, the scenarios with their values by the type of their prop (a text quoted, a bare word that is no value of the type the name of a fixture, a day `ymd(2026, 9, 30)`, an instant `utc(2026, 9, 1, 9, 0, 0)`, a YAML null `none`), then the matrix as this library resolved it (the elaborator must agree with it cell by cell) and `em_laws`, and one `Prop` over the state per declared invariant, translated from the checked predicate. A document with several decision models is printed as one `em_model` per model, each slice with the model it is of. `-o <file>` writes there; `--namespace <Name>` names the model's namespace (default: the file's stem in PascalCase); `--notation <Module>` and `--import <Module>` say what the file imports; `--invariants` prints the `Prop`s only. It refuses a document with a lint error, and says with the line what it has no rendering for (a decimal that is not a whole number: the Lean reading of `decimal` is a whole count of one unit). The output is a function of the text and the options.
- `-` reads standard input.
