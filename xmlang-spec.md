---
title: "xmlang Specification v0.6.1 (draft)"
description: "A YAML-based DSL for Experience Models: the sibling dialect to emlang, recording UX judgment as data, never as geometry"
created: 2026-07-11
last published: 2026-09-16
release: xmlang-v0.6.1
tags: [spec, xmlang, emlang, experience-modeling, event-modeling, ux]
---
# xmlang Specification v0.6.1 (draft)

xmlang is a YAML-based DSL for describing the Experience Model of an event-modeled system. An Experience Model records the UX judgments an Event Model deliberately omits (personas, surface composition, salience, journeys, labels, tokens) and depends on the Event Model strictly one-way. It is the sibling dialect to emlang, in the [decider dialect](emlang-dialect.md) this repository implements; the rationale is in [How Far Does a Machine-Readable UX Spec Go?](https://martinrl.github.io/articles/machine-readable-ux-specs-research.html).

The key words "MUST", "MUST NOT", "REQUIRED", "SHALL", "SHALL NOT", "SHOULD", "SHOULD NOT", "RECOMMENDED", "MAY", and "OPTIONAL" in this document are to be interpreted as described in [RFC 2119](https://www.rfc-editor.org/rfc/rfc2119).

## Transformers

This specification uses **transformer** for anything that turns the model pair (Event Model + Experience Model) into a concrete experience: a build-time code generator, a runtime interpreter rendering over a component vocabulary, or a human or agent hand-building UI against the models. Every normative statement addressed to "conforming transformers" binds all three equally; where earlier drafts said "generator", read "transformer".

## Overview

- An xmlang file MUST be a valid YAML file
- The RECOMMENDED file naming convention is `*.xm.yaml`, alongside the Event Model's `*.em.yaml`
- The root object MAY contain the keys `xmlang`, `model`, `personas`, `surfaces`, `journeys`, `labels`, and `tokens`
- The root object MUST NOT contain other keys (`xm-unknown-key`)
- `xmlang` is RECOMMENDED and MUST be a string naming the specification version this document targets (e.g. `"0.2"`); its absence SHOULD be reported as a warning (`xm-version-missing`)
- Every root key is OPTIONAL: an Experience Model is adopted judgment by judgment, and an empty document is a valid (vacuous) Experience Model
- A file MUST hold one YAML document. A second document is not read and MUST be reported as an error (`xm-malformed`)
- Wherever this specification fixes the keys of a mapping (the root, a persona, a surface, a composition item, a `fields` map, a journey, the reserved keys of a label map), any other key MUST be reported as an error (`xm-unknown-key`); and a value that has not the shape stated (a scalar where a list is required) MUST be reported as an error (`xm-malformed`). A tool MUST NOT pass over either: a key that is silently ignored is a judgment its author believes is recorded

```yaml
---
xmlang: "0.6"
model: billing.em.yaml

personas:
  Accountant:
    roles: [accountant]

surfaces:
  Dashboard:
    compose:
      - v: OutstandingInvoices
      - v: RecentPayments
      - c: PayInvoice
```

## The one-way dependency rule

- Every reference from an Experience Model to an Event Model element (view, command, slice, field, actor role, position, rejection) MUST resolve against the Event Model
- A dangling reference MUST be reported as an error by conforming tools
- The Event Model MUST NOT reference the Experience Model; nothing in this specification is visible from emlang
- The `model` key names the Event Model document(s) references resolve against
- `model` MUST be a string or a list of strings (paths or URIs of emlang documents)
- Several `model` documents are read in the order written and resolved as one; a slice name declared by two of them MUST be reported as an error (`xm-model-collision`)
- If `model` is absent, tools MAY resolve references against a model supplied out of band (e.g. a CLI argument), and MUST report an error if no model is available while references exist

```yaml
# ✅ Valid
model: billing.em.yaml

# ✅ Valid
model:
  - billing.em.yaml
  - onboarding.em.yaml
```

## The geometry prohibition

The single rule that separates xmlang from every failed Model-Based UI dialect: **an Experience Model records judgment as data, never as geometry.**

- Memberships, orderings, tiers, names, and tokens are expressible
- Coordinates, dimensions, grids, containers, and breakpoints are NOT expressible; this specification defines no geometric vocabulary and future versions MUST NOT add one
- List order in this specification expresses precedence of importance, never spatial position
- This rule is no longer only a discipline: it was deliberately challenged on its weakest ground by a [pre-registered experiment](https://martinrl.github.io/articles/xmlang-geometry-experiment.html) (v0.3.0-experimental `slot: header|body|footer`) and re-affirmed by its own decision rule — every candidate annotation on the testbed restated a default, and the only genuine placement judgments sat below the key's granularity, demanding exactly the per-field region axis the slope predicts (see the v0.4.0 changelog)
- Conforming tools MUST NOT interpret any `props` content as geometry
- Arrangement of composed elements on a rendered surface is out of scope by design: it belongs to the concrete-UI stratum (agents and humans), pinned by generated verification, not to the model

## Personas

- `personas` MUST be an object mapping persona names to persona definitions
- A persona definition MAY be empty (null value in YAML)
- A persona MAY contain a `roles` key: a list of the Event Model actor roles the persona holds (the role of an `a:` initiator)
- `roles` MUST be a list of strings. Its order carries no meaning. A role matching no actor initiator role SHOULD be reported as a warning (`xm-unknown-role`); the role of an automation or of a translator is no role a person holds, and no command is ever rendered for it
- A persona MAY hold several roles: one person acting in several capacities. Two personas MAY hold the same roles
- Roles compare normalized, as the decider dialect defines it (rule 8): leading characters that are not letters or digits are stripped, the rest is trimmed and lowercased. Letters, digits and case are Unicode's, culture-invariant. Roles are RECOMMENDED to be written undecorated and lowercase (`host`, `player`): decoration in an Experience Model has no reader
- A persona with no `roles` is an observer: surfaces apply to it and no command is rendered to it
- A persona MAY contain a `props` key; `props` is free-form (goals, device, context, accessibility needs)
- A persona MUST NOT contain keys other than `roles` and `props` (`xm-unknown-key`). There is no `role` key: one fact has one spelling

```yaml
personas:
  Accountant:
    roles: [accountant]
    props:
      goal: close the books by the 5th
      device: desktop, dual monitor
      accessibility: keyboard-first

  Auditor:
    roles: [accountant]      # two personas MAY hold the same roles

  Host:
    roles: [host, player]    # one person in two capacities: the host also plays

  Visitor:                   # no roles: an observer
```

That the host also plays is not derivable: the Event Model says who may send a command, not who a person is. The line `roles: [host, player]` is the smallest example there is of what an Experience Model is for.

## Surfaces

A surface is what the user has in front of her (a screen, modal, drawer, card, or chat pane); the noun is deliberately modality-neutral.

- `surfaces` MUST be an object mapping surface names to surface definitions
- A surface definition MUST contain a `compose` key and MAY contain `for`, `during`, and `props` keys, and MUST NOT contain other keys (`xm-unknown-key`)
- `for` MUST be a list of persona names declared under `personas`; if absent, the surface applies to all personas
- `compose` MUST be a list of composition items
- A composition item MUST contain exactly one of `v:` (a view) or `c:` (a command), referencing an Event Model element. Beside it a view item MAY contain `fields` and `self`, a command item `prominence`, `confirm` and `then`, and neither any other key (`xm-unknown-key`)
- `compose` MUST contain at least one view item and MAY contain command items; a surface composing no view MUST be reported as an error (a bare command form is not a composable surface; it remains reachable through the defaults, see Defaults)
- Item order within `compose` expresses descending importance, not position
- A surface's on-screen heading is its label (see Labels); a surface without a label defaults to its name

### Phase activation with `during`

- A decision model is in one **position**: `absent` (no event of it exists), one of its phase values, or `present` if its state element declares no `phase`. Positions are the Event Model's (see the [decider dialect](emlang-dialect.md), "The lifecycle"); `absent` and `present` are reserved
- A surface MAY contain a `during` key naming the positions, of **the one decision model the surface is about**, in which it is active
- `during` MUST be a list of positions (valid when every value belongs to exactly one decision model) or a map from a decision model's name to a list of its positions
- A map key MUST be the name of a decision model, exactly as its state element writes it (a swimlane on a state carries no meaning and is no part of its name)
- Phase values resolve against the enum that types a prop named `phase` on an Event Model state element (`s:`, the decider dialect's decision model). The enum is declared in the Event Model's root `types:` section and named on the prop (`phase: AuctionPhase`, with `AuctionPhase: lobby | started | ended` in `types:`, declares the values `lobby`, `started`, `ended`); phase values are namespaced by decision model
- A `during` value that is no position of its decision model MUST be reported as an error (`xm-unknown-phase`); it activates nothing
- A bare `during` value that more than one decision model has MUST be reported as an error (`xm-ambiguous-phase`); the map form disambiguates
- `during` MAY name `present`. It MUST NOT name `absent` (`xm-unknown-phase`): a surface about no instance carries no `during`
- A surface without `during` is about no instance. It is active in every position, and it is what the entry and navigation defaults range over. It fills no cell
- `during` × `for` is the activation lattice: a **cell** is one persona in one position. Positions of different decision models are never combined. Fine selection within one cell is derived from the Event Model; see Defaults. This is a considered rejection of a general `when:` predicate language, which would be redundant
- A persona who has a `during`-bound surface in some phase of a decision model and none in another SHOULD be reported as a warning, once per empty cell (`xm-cell-empty`): an instance she can open in one phase leaves her with nothing in the next
- A persona whose surfaces in a phase render her none of the commands that are taken there MAY be reported as an info finding (`xm-persona-waits`). Waiting is a design, not a defect; an observer is not reported

```yaml
surfaces:
  Bidding:
    during: [started]
    compose:
      - v: CurrentLot
      - c: PlaceBid

  Lobby:
    during: [lobby]
    for: [Host]
    compose:
      - v: LobbyRoster
      - c: StartAuction

  Standings:
    during: { Game: [ended] }        # map form: the decision model named, for multi-decider models
    compose:
      - v: Scoreboard

  SupplierRecord:
    during: [present]                # a decision model without phases: the record, once it exists
    compose:
      - v: SupplierDetails
```

> Non-normative. Fine selection within a cell was declared inexpressible in v0.2 and implemented as a hand-written selector in every product. It is derivable. Read the phase's slices in order; each state-change slice ends in the view the actor sees next. A viewer's position is the terminal view of the last slice whose event advanced her: her own command's event moves her (PlaceBid → the waiting surface), an automation's event moves everyone (LotRevealed → the results surface), an event of a role she does not hold moves her (StartAuction → the bidding surface, for a player), and a peer's event (of a role she holds, sent by someone else) does not. A viewer who holds no role (an observer, a viewer without a persona) has no act of her own to be left waiting at, so every event moves her, among the surfaces that are for nobody in particular: the round's card, the results when the round is scored, the next card when the host goes on. That is why a surface that addresses a participant ("your bid is placed") declares `for:`. Left for nobody in particular it is hers too, the first player's bid takes her there, and `xm-self-without-for` reports it. No clause of this rule guards against it: the one that did ("a person's act does not move her") also left her on the last round's results when a person, the host, opened the next round. The rule is about capacity, so it is worded by role and not by persona: a host who also plays is not moved by another player's bid. With the hosts holding both roles, the rule picks the surface the hand-written selectors of the three testbed games pick in the 57 situations of their conformance test (one of them, a tap-through, is navigation and is selected by neither). On a line-of-business model with one record surface per persona per phase the rule is trivially true. Where a surface is entered by no event at all, the transition is navigation or a missing command, never a predicate.

### View items and field salience

- A view item MAY contain a `fields` key classifying the view's fields into salience tiers
- `fields` MUST be an object whose keys are drawn from `primary`, `secondary`, and `on-demand` (`xm-unknown-key` otherwise), each holding a list of field names from the view's `props` in the Event Model. A view's props are those of its props-richest occurrence in the Event Model
- A field not listed in any tier defaults to `primary`
- Within a tier, list order expresses descending importance; fields defaulted into `primary` (not listed anywhere) follow the listed primary fields, in Event Model prop order
- A prop annotated `(@param)` is an input of the projection, not a field: unlisted, it is not defaulted into any tier; listed, it stays in the tier written
- A view item that writes a `primary` list and leaves a projected prop of the view in no tier SHOULD be reported as a warning (`xm-field-untiered`): the prop joins `primary`, which an author who enumerates what matters seldom means. A view item with no `primary` list takes the default on purpose and is not reported
- A field name not present on the referenced view MUST be reported as an error

### View items and viewer identity with `self`

- A view item MAY contain a `self` key naming the field that carries player/user identity, so transformers can distinguish the viewer's own row or entry (highlighting "you" in a roster or scoreboard)
- `self` MUST be a string: a field name on the referenced view, optionally followed by `.` and a member name when the field's item type is complex (e.g. `players.playerId` where `players: Player[]` and `Player` carries a `playerId`)
- The first segment MUST resolve to a field on the referenced view; an unresolvable first segment MUST be reported as an error (`xm-self-field-missing`)
- Segments beyond the first name a member of the field's item type; tools MAY verify them when the item type is machine-readable, and transformers MUST resolve them
- A surface that composes a view with `self` tells the viewer something about herself (her row, her answer, "your bid is placed"). A written surface that does so and declares no `for:` is also a surface of the viewer without a persona, who has no entry of her own, and MAY be reported as an info finding (`xm-self-without-for`): where the surface's copy addresses a participant it wants a `for:`; where the view merely marks a row nobody has to have, it is harmless. The selection default has no clause that keeps her off such a surface (an event that ends in its view takes her there, as it takes anyone who holds no role): the `for:` is the remedy and this finding is the guard
- `self` declares **where identity lives**, nothing more. This is a considered rejection of viewer-relative expressions (`viewer.hasBid`, `row.playerId == viewer.id`) and of a `viewer-is-host:` flag: viewer-conditional composition is already covered by `for:` persona pairs, and everything finer is concrete-stratum selection (see `during`)

### Command items and action prominence

- A command item MAY contain a `prominence` key
- `prominence` MUST be one of `primary`, `secondary`, or `overflow` (`xm-malformed` otherwise)
- If absent, `prominence` defaults to `primary`
- A command item MAY contain a `confirm` key
- `confirm` MUST be a boolean; if absent it defaults to `false`; a non-boolean value MUST be reported as an error (`xm-confirm-not-boolean`)
- `confirm: true` states that the transformer MUST obtain the viewer's explicit assent before issuing the command; the form of assent (dialog, inline second step, typed re-entry) is transformer-defined and MUST NOT be expressed in the model
- The assent copy is the command's `$confirm` label (see Labels); absent, transformers MUST use the command's own label in a generic question
- `confirm` records a judgment about consequence and friction, never about geometry or degree; it is the whole of xmlang's confirmation vocabulary, and future versions MUST NOT add a tier, placement or style axis to it. Conforming tools MUST NOT derive `confirm` from an Event Model compensation fact
- More than half of the commands composed on one surface carrying `confirm: true` SHOULD be reported as a warning (`xm-confirm-habituation`), on a surface composing at least two commands: one of one is "more than half" and no habit
- A command item MAY contain a `then` key naming the surface the viewer is returned to after the command is accepted
- `then` MUST be a single surface name declared under `surfaces`; an unknown name MUST be reported as an error (`xm-dangling-ref`)
- The named surface MUST apply to every persona of the composing surface to whom the command is rendered; a mismatch MUST be reported as an error (`xm-then-persona-mismatch`). A persona who is not rendered the command never takes its `then`
- `then` expresses a return, never an advance. The advance is the Event Model's: the terminal view of the command's slice names what the actor sees next (see Defaults). A `then` naming the surface the destination default gives restates the default and SHOULD be reported as an info finding (`xm-then-restates-default`)
- `then` is never conditional and never selects an instance. A command whose destination depends on the outcome is two commands in the Event Model; a rejected command always re-presents the issuing surface; "the next item" is a worklist view or a command, not a destination

```yaml
surfaces:
  Dashboard:
    for: [Accountant]
    compose:
      - v: OutstandingInvoices
        fields:
          primary: [amount, dueDate]
          secondary: [invoiceNumber]
          on-demand: [auditTrail]
      - v: CashPosition
      - v: RecentPayments
        self: payer.accountId
        fields:
          secondary: [payer, method]
      - c: PayInvoice
        prominence: primary
        then: Dashboard          # return to the worklist; the default would show the paid record
      - c: ExportCsv
        prominence: overflow
      - c: VoidInvoice
        prominence: overflow
        confirm: true            # consequence to others: posted amounts are reversed
```

- A view or command not composed onto any surface remains reachable through the defaults (see Defaults). Composition aggregates: it can scope a view with `for:`, and it never takes a command from a persona who holds its role. A persona who may send a command by the Event Model while every surface that composes it excludes her by `for` keeps its bare form, and SHOULD be reported as a warning (`xm-command-composed-elsewhere`): the command is not lost, and that is seldom what the author meant
- A command composed on a surface that is rendered to none of the personas the surface applies to (none of them holds the role of one of its actor initiators) SHOULD be reported as a warning (`xm-command-trigger-mismatch`). A command composed on a surface bound to a phase in which the Event Model does not take it is always disabled there and SHOULD be reported as a warning (`xm-command-phase-mismatch`)

## Journeys

- `journeys` MUST be an object mapping journey names to journey definitions
- A journey definition MUST contain a `slices` key and MAY contain `for` and `props` keys, and MUST NOT contain other keys (`xm-unknown-key`)
- `slices` MUST be a non-empty list of slice names defined in the Event Model, in traversal order
- `for` MUST be a list of persona names declared under `personas`; if absent, the journey applies to all personas
- A journey is the material for generated cross-slice walkthrough tests: conforming transformers SHOULD chain the per-slice generated scenarios in journey order
- A step whose command only actors initiate, none of whose roles a persona of the journey holds, SHOULD be reported as a warning (`xm-journey-step-unperformable`). A step an automation performs is observed, not performed, and is not reported; a journey for several personas is a relay, and a step is fine if any of them performs it

```yaml
journeys:
  MonthEndClose:
    for: [Accountant]
    slices:
      - ReviewOutstandingInvoices
      - PayInvoice
      - ExportMonthlyReport
```

## Labels

Labels are nested maps keyed by **exact element names**. There is no path grammar: a label key is compared verbatim against Event Model and Experience Model element names, which makes the label section rename-indifferent by construction (renaming an element breaks its label key loudly at lint, never silently at a separator). This is a considered rejection of the v0.1 dotted-path form (`View.field`), which collided with element names containing `.`, `/`, or spaces, and of any slug-normalization scheme.

- `labels` MUST be an object mapping locale tags ([BCP 47](https://www.rfc-editor.org/rfc/rfc5646)) to label maps
- A label map MAY contain a `register` key with a free-form value describing the copy register (e.g. formal, informal)
- Every other key of a label map MUST be the exact name of a command, view, surface, journey, persona, or rejection; a rejection key takes the string form only. A rejection is any rejection the Event Model declares: by an `x:` step, or only by naming it in `absent:` or `otherwise:` (the decider dialect's "declared by naming")
- The value of an element key MUST be either:
  - a string: the element's own label, or
  - a map whose keys are field names on that element (for views and commands) plus the reserved keys below
- The value of a field key MUST be either a string (the field's label) or a map of reserved keys
- Reserved keys (recognized at both element and field level unless stated):
  - `$self` — the element's or field's own label (used when sibling field keys are present)
  - `$empty` — empty-state copy shown when the element or field has no content (an empty list, no winner)
  - `$confirm` (command level) — the assent question shown when the command is composed with `confirm: true`
  - `$values` (field level) — a map from the field's declared enum values (the cases of the enum that types the prop, declared in the Event Model's `types:`) to labels; a key that is not a declared value MUST be reported as an error (`xm-orphan-label`)
- Any other key beginning with `$`, and any key but a reserved one in a field's map, MUST be reported as an error (`xm-unknown-key`)
- A label key that resolves to no element, and a field key that resolves to no field on its element, MUST be reported as an error (`xm-orphan-label`)
- A label string MAY be an [ICU MessageFormat](https://unicode-org.github.io/icu/userguide/format_parse/messages/) message restricted to simple arguments `{name}` and plural arguments `{name, plural, …}`; `select` and nested conditionals MUST NOT be used and MUST be reported as an error (`xm-label-grammar`). An argument MUST name a scalar field of the labelled element or, for a surface label, of one of the surface's composed views; an unresolvable or ambiguous argument MUST be reported as an error (`xm-label-arg-missing`)
- A surface's on-screen heading remains its label. A heading that carries data is a surface label with an argument; this specification defines no `heading` or `subheading` key
- Labels are the source of accessible names in generated verification (aria snapshot baselines); an element without a label defaults to its Event Model name
- Labels are looked up, never derived: what a transformer computes from the model pair (see Defaults) carries element names, which are the label keys, and no copy. The assent question of a confirmed command is its `$confirm` label; absent, the command's own label as a question. Where a transformer has no locale to prefer, it uses the first locale of the document

```yaml
labels:
  sv:
    register: lekfull
    PlaceBid: Lägg bud!                # element label, string form
    "Screen / Round results":          # map form: field labels under the element
      trueWorth: Sant värde
      pricePaid: Bud
      winnerIds:
        $self: Vinnare
        $empty: Alla bjöd över!        # empty-state copy for this field
  en:
    PlaceBid: Place bid
    NotEnoughPlayers: At least two players are needed.   # a rejection, string form only
    EndAuction:
      $self: End auction
      $confirm: "End the auction now? No more bids can be placed."
    "Screen / Round results":
      trueWorth: "True worth: {trueWorth}"                  # an ICU argument over a scalar field
      phase:
        $self: Status
        $values: { lobby: Waiting, started: Bidding, ended: Closed }
```

## Tokens

- `tokens` MUST be an object conforming to the [Design Tokens Format Module](https://www.designtokens.org/tr/drafts/format/) (DTCG), using `$type` and `$value`
- Tokens are the sanctioned visual vocabulary: conforming transformers SHOULD treat them as the design-token source, and token lint in the verification harness SHOULD treat any value outside this vocabulary as a violation
- This specification imposes no structure beyond DTCG conformance

```yaml
tokens:
  color:
    brand:
      $type: color
      $value: "#0B5FFF"
  spacing:
    md:
      $type: dimension
      $value: 16px
```

## Defaults

An Experience Model refines a default experience; it never creates the experience from nothing. In the absence of a section (or of the whole file), conforming transformers MUST provide:

| Absent | Default |
|---|---|
| `personas` | One implicit persona per actor role of the Event Model (the role of an `a:` initiator, compared normalized). Its name is the role as first written, leading decoration stripped; its `roles` is that one role. An automation and a translator give no persona |
| `surfaces` | One surface per slice a person can use: a slice with an actor initiator, or a view slice whose view is not an automation's input. Every field `primary`; every action `primary`; active in all positions; for all personas |
| `journeys` | No cross-slice walks; per-slice scenarios only |
| `labels` | Event Model names as labels and accessible names |
| `tokens` | No sanctioned vocabulary; token lint inert |

When `surfaces` is present, the default surface of a slice holds what the written surfaces leave: its views that no surface composes, and its command for every persona who may send it and to whom no surface applying to her composes it. A slice with nothing left gives none. A default surface with no view is a **bare form**. An Experience Model can scope a view with `for:`; it cannot take a command from a persona who holds its role.

A slice initiated only by automations or translators gives no default surface, and a view that is an automation's input (a `v:` step before an `auto:` step) gives none unless a surface composes it.

How a composed command collects its input (in place, or on a page of its own) is the transformer's; such a page is the item's rendering, not a surface.

Composed commands SHOULD render after all of a surface's view content, including on-demand disclosures (the geometry experiment's C1 baseline showed transformers genuinely vary on this ordering; stating the default buys the determinism at zero vocabulary cost). The abstract surface is therefore two ordered lists: views, then commands, each in compose order. A view's fields MAY be split across such rendered regions by transformer judgment — that split is deliberately not expressible in the model.

Bare command forms (the default surface of a command, including commands that legitimately have no backing view, like a create or join form) MUST remain reachable; the concrete form is transformer-defined (a generated page, an interpreter's default form, a hand-written route).

### Navigation and enablement defaults

These rows are the default experience, normatively. The reference implementation holds them as a function (`XmResolver`, in the `Xmlang` package): from the Event Model, the Experience Model, a viewer and a position to the abstract surface (views with their fields by tier; commands with prominence, confirm, the role clause, enablement and destination; names and label keys, no copy, no geometry). A transformer's conformance is a test against it. What the rows need and neither model holds is the transformer's input: which persona the viewer is, the position of the instance in view, and the slice whose event last advanced her. A fourth thing, whether a state guard holds now, is asked of the decider.

| Absent | Default |
|---|---|
| Entry surface | A persona's entry surface is the first surface in document order that applies to the persona and carries no `during`, whether or not it renders her a command. A persona with no such surface enters through the bare form of the first command, in Event Model order, that she may send and that is taken in `absent`; failing that, of the first command she may send |
| Global navigation | The surfaces the entry rule ranges over, in document order; `during`-bound surfaces are reached through destinations and links; a surface bound to a terminal phase (one in which no command is taken) offers a return to the entry surface |
| Destination after a command | `then`, if written. Otherwise the command's resulting phases are those named by `enters` on the last event of its slice that carries one, or the issuing position if none does (on a surface that is not bound to the command's decision model: any of the phases the command is taken in). For each, the destination is the surface the selection default gives the viewer in that phase when this slice's event is the last to have advanced her; if no `during`-bound surface of that cell composes the slice's terminal view, the first `during`-less surface applying to her that composes it; if there is none, or it is the issuing surface, the issuing surface (stay), unless the issuing surface is not active in that phase: then the surface the selection default picks there. Several resulting phases give one destination each; the phase the instance is in after the command picks. A rejected command re-presents the issuing surface |
| Selection within a cell | If the cell holds one `during`-bound surface for the viewer, that surface. If several: the surface composing the terminal view of the slice of the most recent event that advanced the viewer and whose terminal view a surface of the cell composes. An event advances every viewer but a peer: it does not advance a viewer who holds one of the roles of its slice's actor initiators when another viewer was its actor. So her own act advances her, an event whose slice has no actor initiator (an automation's or a translator's) advances everyone, and a viewer who holds no role (an observer, a viewer without a persona) is advanced by every event. Where several surfaces compose that view, or no event qualifies, a surface rendering her a command taken in the cell's phase comes before one that does not; then document order |
| Enablement | A command is rendered to a persona only if one of the persona's `roles` matches the role of one of the command's actor initiators; this holds for composed commands and bare forms alike. A rendered command that the lifecycle refuses in the position in view (the position is not in the command's `during`) is rendered disabled with the label of the rejection the Event Model declares for it there (`otherwise:`, or the model's `absent:`), never hidden. A rendered command that the lifecycle takes may still be refused by a **state guard**: a rejection of its slice, other than the lifecycle's, for which the Event Model holds a rejection scenario and a success scenario in the same position, with equal `when` props and different `given`. Where the transformer can form the command without the viewer's input, it MUST ask the decider before rendering (decide on the current state, appending nothing) and render the command disabled with the label of the state guard that answers; never hidden by state alone. Every other rejection is reported after the attempt. A `during`-less surface is about no instance: a command that is taken in `absent` needs none and is taken, whatever is in view. Every other command addresses an instance, and both steps apply to that instance: the instance in view, when it is of the command's decision model (a bare form reached at a game: its position is known, and the command is taken there or rendered disabled with the rejection declared for that position); otherwise an instance the surface does not fix (a row of a worklist), which the transformer decides row by row. A transformer that draws a worklist therefore asks with no instance in view: asked with one, it is told about that one |
| Required input | A command prop is required iff some rejection scenario rejects its absence |
| Bulk actions | A command whose prop is a list of a composed view's item identity is offered over the viewer's selection of that view |
| Links | A view field typed as another view's identity links to the surface composing that view for the persona |
| Unidentified viewer | A viewer for whom the transformer has no persona. She lacks an identity, not a role. She sees the surfaces with no `for:`. A command is rendered to her only if a person may send it and it can be sent without an actor identity: the actor prop its event carries (decider rule 8) is not a prop of the command. She has the bare form only of such a command that no surface composes: she holds no role, so for her a `for:` does scope a command. At an instance in view she is routed to the bare form of the first such command taken in the instance's position, where one exists. Where none exists the selection default picks her surface as it does for anyone: she holds no role, so every event advances her, and it moves her among the surfaces with no `for:` |

Non-normative. Which persona a viewer is, is the transformer's input (a sign-in, a claim, the actor identity an instance's events carry for her). Where roles are taken by acting, the persona with the fewest roles that holds every role she has acted in is the natural choice. Such a persona is held at the instance she acted in: with no instance in view (a catalog, an entry surface) she has acted in nothing that is in view, the transformer has no persona for her there, and a command that can be sent without an identity is rendered to her, as to anyone (somebody who is a player in one game is offered the opening of another). The reference resolver answers for the viewer it is given: asked about the catalog as a player at a game, it withholds the opening (she holds no host role) and renders it to the host and to the viewer without a persona. That is intended; the question to put with no instance in view is the one with no persona. A persona the transformer has of its own (a sign-in: the accountant) is held everywhere. An author should know what the last row implies: in a model whose commands never carry the actor (the server stamps it), a surface with no `for:` that composes a command offers it to anyone.

The reference resolver computes every row of this group but three: required input, bulk actions and links are stated here and computed by no shipped code.

This is exactly the wireframe: given a viewer, a position and a history, the default experience is a pure function of the Event Model, and the reference implementation contains that function. Each Experience Model entry replaces one informal artifact (a persona doc, a sitemap, a journey map) with machine-leveraged data.

## Non-goals (considered and rejected)

Recorded so they are not re-litigated one deadline at a time:

- **Geometry** — see The geometry prohibition
- **A `when:` predicate language** for fine surface selection — rejected because redundant, not only dangerous: fine selection is derived (see Defaults); anything else `when:` would express is a missing phase value, a missing command (an intent with no event), or a decider guard
- **Viewer-relative expressions** and `viewer-is-host:` — `self` names where identity lives, `for:` covers persona-split surfaces; the rest is concrete-stratum selection
- **`format:` hints** (`format: money`, date patterns, precision) — every formatting judgment is either derivable (an Event Model `decimal` plus the locale of the label map) or concrete-stratum residue; a format vocabulary is the inner platform's first brick
- **Polling, timing, and transport** — when a surface refreshes and how state moves are concrete-stratum decisions (non-normative note: a useful heuristic is that a surface with no typed-input command and a non-terminal phase is a waiting surface, but that inference belongs to the transformer, not the model)
- **Entry surface keys** — document order expresses the entry surface (see Defaults); the judgment is positional, which is this specification's "order = importance" doctrine
- **Wizard steps and command-prop grouping** — a multi-step interaction with intermediate state is several slices (a draft and its edits); chunking one command's fields is concrete; groups need labels, so the first instance demands a new element kind
- **Conditional and instance destinations** (`then-on-reject`, `then: next`) — a destination that depends on outcome is two commands; "the next item" is a worklist view or a command
- **A `heading` or `subheading` key** — a heading is the surface's label, with an argument when it carries data; a field promoted out of its tier into a region is `slot:` again
- **Posture** (read-only/editable, sovereign/transient) — editable follows from composing a command; the rest is a container property
- **Presentation modality** (modal, drawer, inline, page edit) — placement
- **Undo pairing** — which command compensates which is an Event Model fact; xmlang decides friction and prominence only
- **Per-command hide/disable** — hide-by-role is `for:` plus the enablement default; disable-by-state is the enablement default; a switch restates a design-system-wide rule
- **Confirmation tiers** (`impact:`, type-to-confirm) — degree of friction is the transformer's rendering of consequence; `prominence: overflow` with `confirm: true` is the strong form
- **Message channel, loading thresholds** — fixed once per design system in every system surveyed, never per action; timing is already a Non-goal
- **Related-surface edges, topology archetypes, master-detail arrangement, site IA across Event Models** — identity lineage derives the relation; arrangement is geometry; whole-product shape is a graph property of the Event Model

### Deferred, with a re-open condition

- **Status criticality per enum value** — a closed semantic tier (`negative | critical | positive | neutral | information`) per declared enum value, which tokens then bind. Not derivable, not geometry, recorded per value by four design systems. One instance across four testbeds; a token-naming convention (`color.status.<value>`) carries it today. Re-open when a second line-of-business model needs a semantic state the token path cannot express

## Lint rules

Conforming tools SHOULD implement at least:

| Rule | Severity | Meaning |
|---|---|---|
| `xm-dangling-ref` | error | A referenced view, command, slice, or field does not exist in the Event Model, or a `then` names no surface |
| `xm-unknown-key` | error | A root, persona, surface, composition item, `fields` map, journey or label map carries a key this specification does not define there (a leftover `role:` among them) |
| `xm-malformed` | error | A value has not the shape this specification fixes: a scalar where a list is required, a `prominence` outside the three, a second YAML document in the file |
| `xm-model-collision` | error | A slice is declared by more than one of the `model` documents |
| `xm-unknown-persona` | error | A `for` list names an undeclared persona |
| `xm-orphan-label` | error | A label key resolves to no Event Model or Experience Model element, or a field key to no field on its element; a rejection's label is written in the map form |
| `xm-surface-without-view` | error | A surface composes no view (bare command forms fall back to defaults) |
| `xm-self-field-missing` | error | A `self` path's first segment resolves to no field on the referenced view |
| `xm-unknown-phase` | error | A `during` value is no position of its decision model (a phase value, or `present` for a model without phases); or it is `absent`; or a map key names no decision model |
| `xm-ambiguous-phase` | error | A bare `during` value belongs to more than one decision model |
| `xm-confirm-not-boolean` | error | `confirm` is not `true` or `false` |
| `xm-then-persona-mismatch` | error | A `then` surface does not apply to every persona of the composing surface to whom the command is rendered |
| `xm-label-arg-missing` | error | A label argument resolves to no scalar field of the labelled element or, for a surface, of its composed views, or resolves ambiguously |
| `xm-label-grammar` | error | A label uses ICU constructs beyond simple and plural arguments |
| `xm-unknown-role` | warning | A role of a persona matches no actor initiator role in the Event Model; one finding per role |
| `xm-confirm-habituation` | warning | More than half of the commands composed on one surface carry `confirm: true`, on a surface composing at least two |
| `xm-command-trigger-mismatch` | warning | A composed command is rendered to none of the personas its surface applies to (all personas when it has no `for:`): none of them holds the role of one of its actor initiators. An automation does not count |
| `xm-command-phase-mismatch` | warning | A command is composed on a surface bound to a phase in which its declared `during:` does not take it: there it is always disabled |
| `xm-command-composed-elsewhere` | warning | A persona may send a command by the Event Model, and every surface that composes it excludes her by `for`: she is left its bare form |
| `xm-cell-empty` | warning | A persona has a `during`-bound surface in some phase of a decision model and none in another phase of that model; one finding per empty cell |
| `xm-field-untiered` | warning | A view item writes a `primary` list and leaves a projected prop of the view in no tier, so the prop joins `primary` |
| `xm-journey-step-unperformable` | warning | A journey step's command has only actor initiators and no persona of the journey holds one of their roles |
| `xm-origin-mismatch` | warning | An Event Model actor's origin (`a: Role /origin`) names a surface, and that surface applies to no persona who holds the role; origin text matching no surface at all is free text |
| `xm-surface-shadows-view` | warning | A surface name equals an Event Model view name; the Event Model likely modeled a surface instead of data |
| `xm-version-missing` | warning | The document carries no `xmlang` version key |
| `xm-then-restates-default` | info | A `then` names the surface the destination default gives (the dead-weight metric) |
| `xm-persona-waits` | info | In a phase where some command is taken, the surfaces bound to that phase render a persona none of the commands taken there. An observer is not reported |
| `xm-self-without-for` | info | A written surface composes a view with `self:` and declares no `for:`: it tells the viewer something about herself, and it is also shown to a viewer without a persona; one finding per such view |
| `xm-cell-ambiguous` | info | Two `during`-bound surfaces in one cell compose the same view and neither composes a command; suppressible |
| `xm-screen-lane-view` | info | An Event Model view sits in a screen-shaped lane (e.g. `Screen /`), i.e. the Event Model names surfaces rather than data; suppressible — xmlang observes Event Model naming, it never legislates it |

Where a rule asks who may send a command, where a command is taken or where a surface is active, it asks what the defaults ask: the reference linter and the reference resolver run the same code. `xm-phase-uncovered` (v0.2) is removed: it returned early on every document with a surface that carries no `during`, which is every document with a catalog or a worklist, and `xm-cell-empty` reports what it was meant to.

## Document structure

- A file MUST hold one YAML document
- Several `model` documents are read in the order written and resolved as one; a slice name declared by two of them MUST be reported as an error (`xm-model-collision`)
- A tool that reads several Experience Model files as one MUST report a name collision within `personas`, `surfaces`, or `journeys` as an error

## Changelog

**Canonical home (2026-08):** this specification moved from martinrl.github.io to [github.com/MartinRL/xmlang](https://github.com/MartinRL/xmlang), where the reference implementation is co-located (NuGet packages `Xmlang` and `Xmlang.Cli`).

### 2026-12-21 — one selection rule again

No version is cut and nothing is kept compatible. Driven by two decisions the owner of the first application took the same day (the host, a person, sends "next" and "end"; the round results are for everyone), and by 39 moments of three games asked of the resolver under both rules (`rfcs/0001-evidence/X3-selection-for-nobody.md`).

- **Selection**: one rule for every viewer. An event advances every viewer but a peer: one who holds a role of its slice's actor initiators and was not its actor. A viewer who holds no role is advanced by every event, an observer and a viewer without a persona alike. The clause of the entry below ("a viewer without a persona is advanced only by an event whose slice has no actor initiator") is withdrawn: it kept her off a waiting surface that declared no `for:`, and it kept her on the previous round's results when a person opened the next round
- **The guard** against a surface that addresses a participant and is for nobody in particular is the document's own `for:`, and `xm-self-without-for` reports its absence. The selection default has no clause for it
- **The reference implementation**: `XmResolver.Advances` is that one rule, and `xm resolve` names, for a viewer without a persona, the surface a person's slice moves her to (for some hours it named none)

### 2026-12-21 — the viewer without a persona, after an application met her

No version is cut and nothing is kept compatible. Driven by the first application of the resolver (kvissig.se, results K6 and K8), which drew a stranger at a started game what the Defaults said and found one answer no person should be given.

- **Selection** (withdrawn the same day: the entry above): a viewer without a persona is advanced only by an event whose slice has no actor initiator. "She holds none of the roles of its slice's actors" was written for a persona of another role; read for a viewer with no role it made every player's answer hers to be moved by, and landed her on a waiting surface that said "your bid is placed"
- **Enablement**: on a surface without `during`, a command that needs an instance is answered for the instance in view when that instance is of the command's decision model (taken, or refused with the declared rejection). "Per instance" is left for a worklist: no instance in view, or one of another model
- **Personas** (non-normative note): a persona taken by acting is held at the instance; with no instance in view the viewer has none
- **Lint**: added `xm-self-without-for` (info): a surface that composes a view with `self:` and declares no `for:`
- **The reference implementation**: `XmResolved.Current` is the resolved surface itself and no longer its name; `XmResolved.Routed` is the command of the form a viewer without a persona is routed to; `xm resolve` prints both, and prints a surface without `during` again under each position where an instance in view changes it

### 2026-12-20 — seventeen rulings, several roles, and the Defaults as a function

No version is cut and nothing is kept compatible: the language has one user. Driven by an independent implementation of the Defaults in Lean, which had to decide seventeen things the prose had left open before it could be written (nine of them open in the sense that two honest implementers could differ), and by the declared lifecycle of the decider dialect (`absent:`, `during:`, `otherwise:`, `enters:`), which answers three of them outright.

- **`roles:` replaces `role:`** (persona key, a list, the only spelling): a persona may hold several roles, one person in several capacities. The role clause, the selection default and every rule that reads a role are worded for it. A persona without roles is an observer
- **Positions**: a decision model is `absent`, in one of its phases, or `present`. A surface without `during` is about no instance; `during` may name `present` and never `absent`; a map key is the model's name exactly. A cell is a persona in a position
- **Defaults**: default surfaces only for slices a person can use; views are owed globally and commands per persona, so an Experience Model never removes a command; enablement in two layers (the lifecycle refuses or takes by declaration, a state guard is asked of the decider); the destination follows `enters:`; selection is by role; the unidentified viewer lacks an identity, not a role; implicit personas are named without decoration. Loading: one YAML document per file
- **The reference implementation contains the Defaults**: `XmResolver` (a pure function of the Event Model, the Experience Model, a viewer, a position and the last advancing slice), `XmLabels`, and `xm resolve` in the CLI. The sentence "these rows state what every shipped interpreter ... computed identically" is withdrawn: no shipped interpreter computed any of them
- **Lint**: added `xm-unknown-key`, `xm-malformed`, `xm-model-collision` (errors), `xm-cell-empty`, `xm-field-untiered`, `xm-journey-step-unperformable`, `xm-command-composed-elsewhere` (warnings), `xm-persona-waits` (info). Removed `xm-phase-uncovered`. `xm-command-phase-mismatch` is a warning and reads the declared `during:` only; `xm-confirm-habituation` needs two commands; `xm-unknown-role`, `xm-command-trigger-mismatch` and `xm-origin-mismatch` match actor roles only; `xm-then-persona-mismatch` asks only the personas who are rendered the command; `xm-cell-ambiguous` compares `during`-bound surfaces only
- **Labels**: a rejection key is any rejection the Event Model declares, also one declared only by naming it in `absent:` or `otherwise:`; `$values` keys are the cases of the enum declared in `types:`
- **Withdrawn**: "the Event Model alone determines the default experience". It determines a function, and the function needs a viewer, a position and a history
- Migration: `role: X` becomes `roles: [x]`; a document with a second YAML document is an error

### v0.6.0 (2026-09-14) — interaction judgments, and the derived interaction stratum

Driven by the Interaction Model inquiry ([RFC xmlang-0001](rfcs/xmlang-0001-interaction-model.md), accepted 2026-09-14) and its line-of-business testbed, and by the emlang decider dialect ([RFC emlang-0002](rfcs/emlang-0002-decider-profile.md)).

- **Added `confirm:`** (command item, boolean): the viewer's explicit assent before a command. Form of assent is transformer-defined. Rejects tiers, placement and derivation from compensation
- **Added `then:`** (command item, surface name): return to a surface after an accepted command. Return, never advance; never conditional; never an instance. Provisionally admitted; `xm-then-restates-default` is its dead-weight metric
- **Labels**: rejection names are labelable; reserved `$confirm` (command) and `$values` (field); ICU MessageFormat arguments restricted to simple and plural; surface headings carry data through arguments. Replaces a proposed `heading:` key
- **Defaults**: new sub-table "Navigation and enablement defaults" (entry, global navigation, destination, selection within a cell, enablement, required input, bulk, links, unidentified viewer). **Corrects v0.2**: fine selection within a cell is derived, not inexpressible; the `when:` Non-goal is rewritten as redundant
- **`during` resolves per decision model**: phases come from the decider dialect's `s:` state element (the `State` lane on a view carries no meaning); map form added; `xm-ambiguous-phase`. Fixes a namespace collision in multi-decider models
- **Lint rules v0.6**: eleven rules added (`xm-ambiguous-phase`, `xm-confirm-not-boolean`, `xm-then-persona-mismatch`, `xm-label-arg-missing`, `xm-label-grammar`, `xm-confirm-habituation`, `xm-command-trigger-mismatch`, `xm-origin-mismatch`, `xm-then-restates-default`, `xm-command-phase-mismatch`, `xm-cell-ambiguous`); `xm-unknown-role` compares normalized roles
- **Non-goals**: twelve entries recording what the inquiry rejected; **Deferred**: status criticality per enum value
- Migration: none required; all v0.5 documents remain valid v0.6 documents. Single-decider documents keep the list form of `during`

### v0.4.0 (2026-08-23) — the geometry prohibition re-affirmed

The v0.3.0-experimental `slot:` key is REMOVED by the pre-registered experiment's own decision rule ([pre-registration](https://martinrl.github.io/articles/xmlang-geometry-experiment.html), [raw scores + tripwire log](https://martinrl.github.io/articles/xmlang-geometry-experiment-scores.html)). The experiment falsified H1 twice over at the annotation phase, before the treatment probe:

- **Dead weight (H0-dead-weight)**: the annotation hunt across all 8 BlindBudet surfaces found ZERO genuine non-default slots — provably, since the live design is rendered by the default transformer; every candidate `slot: footer` restated the command default (`xm-slot-restates-default` 5/5)
- **Slope (H0-slope, tripwire b)**: the only placements where live judgment does real work are per-FIELD region splits (secondary scalars as header chrome; a join QR in the header while its view's roster stays body) — below the key's per-item granularity. The first geometry key demanded the second to do any work; logged, never solved
- **Removed**: `slot:`, `xm-unknown-slot`, `xm-slot-restates-default`; the prohibition section regains its unconditional form, now citing the experiment as evidence rather than discipline
- **Kept (the experiment's residue, zero vocabulary)**: a Defaults clarification — composed commands SHOULD render after all view content including on-demand disclosures. The C1 baseline showed all three clean-room transformers genuinely vary here (rubric item 1, 0/3); a stated default closes it without geometric syntax
- The reference implementation is reverted (kvissig.se `3cc6913` → its revert); probe outputs and scoring sheets remain published as the experiment's data

### v0.3.0-experimental (2026-08-23)

The geometry prohibition, deliberately challenged on pre-registered terms ([experiment](https://martinrl.github.io/articles/xmlang-geometry-experiment.html)). Baseline probes (C1) showed the v0.2 pair leaves two region-placement decisions transformer-variable (commands-vs-on-demand order; secondary-scalar placement); this version tests whether one closed region key closes them.

- **Added `slot:`** (composition-item key, experimental): closed enum `header | body | footer`, optional, absent = transformer judgment. Names a region, never a position; per-field regions explicitly rejected
- **Lint**: `xm-unknown-slot` (error), `xm-slot-restates-default` (info — the dead-weight metric)
- **Defaults**: command items default to the footer region; a view's fields MAY be split across regions by transformer judgment
- **Two exits, both pre-registered**: promote to v0.3.0 stable (C1-variable rubric items converge 3/3 in C2, ≥1 genuine non-default annotation, zero slope tripwires) or revert in v0.4.0 with a "prohibition re-affirmed" entry (dead weight, delta ≈ 0, or any tripwire fires)

### v0.2.0 (2026-08-23)

Driven by the first load-bearing use of an Experience Model: a runtime interpreter rendering game screens directly from the parsed xm (field notes in the research article).

- **Added `during:`** (surface key): phase activation resolved against the enum annotation of a `phase` prop on an Event Model `State` lane view. `during` × `for` is the coarse activation lattice; fine selection is normatively left to the concrete stratum. Rejects a general `when:` predicate language
- **Added `self:`** (view-item key): names the field (or `field.member`) carrying viewer identity. Rejects viewer-relative expressions and `viewer-is-host:`
- **BREAKING: labels are nested two-level maps** keyed by exact element names, with reserved `$self` and `$empty` keys. Replaces v0.1 dotted paths, which broke on element names containing `.`, `/`, or spaces
- **Added `xmlang:`** root version key (RECOMMENDED; `xm-version-missing` warning)
- **Defaults rewritten transformer-neutral**: "transformer" (generator | runtime interpreter | human/agent) replaces "generator" throughout; bare command forms "must remain reachable; the form is transformer-defined"
- **Clarified**: tier order is list order and unlisted primary fields follow in Event Model prop order; surface headings are the surface's label; new Non-goals section records rejected extensions (`format:` hints, polling/timing) so they stay rejected
- **Lint rules v0.2**: added `xm-self-field-missing` (error), `xm-unknown-phase` (error), `xm-phase-uncovered` (warning), `xm-version-missing` (warning), `xm-screen-lane-view` (info, suppressible)

### v0.1.0 (2026-07-11)

Initial draft: personas, surfaces (compose, salience tiers, prominence), journeys, dotted-path labels, DTCG tokens, defaults table, six lint rules, the one-way dependency rule and the geometry prohibition.
