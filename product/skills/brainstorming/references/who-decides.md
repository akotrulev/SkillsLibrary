# Who decides what: a worked set

`plan-feature` step 1 reads this file. It calibrates the ask test in `SKILL.md`, `## Who decides what`: a decision is a direction question only when it is **open** (competent product managers in this domain would split on it, and nothing in the system plan, the brief, the glossary or the code leans one way) **and costly to undo** (who may do or see what, what is kept, lost or charged, what people outside the team are told or promised, or a change to the system plan).

## One feature, every decision sorted

A booking system's cancellation feature. The brief says members cancel their own bookings, staff cancel anyone's, and the seat is freed at once.

| Decision | Kind | Why |
|---|---|---|
| Can a member cancel a booking staff made for them? | Direction | Open (products differ), and it decides who may do what |
| Is a late cancellation refunded? | Direction | Open, and it decides what is charged |
| Is the member emailed when staff cancel for them? | Direction | Open, and it decides what someone outside the team is told |
| Is a cancelled booking deleted, or kept with who cancelled it and when? | Default: kept | Common practice; deleting loses the history staff need |
| Is the freed seat bookable at once? | Given | The brief says so; never asked |
| Does cancelling ask for confirmation, naming the session? | Default: yes | Common practice for a destructive action |
| In what order are my bookings listed? | Default: soonest first | Common practice, and cheap to change |
| Can a cancelled booking be restored? | Default: no, book again | Common practice; restoring could double-book a freed seat |
| Is the cancellation a status or a deleted row? | Engineering: a status | How it works inside |
| Is the late-cancellation cut-off stored per session or per studio? | Engineering: per studio | How it works inside; the refund rule above is the direction call |

Three questions reach the user, and the framing is not one of them: the brief was approved with the system plan. Everything else lands in the spec's `## Defaults taken` and `## Engineering calls`, which the user reads once at step 9.

## The signs of a default dressed as a question

- **The options are one sensible answer and strawmen.** "Soonest first / Random / Alphabetical by instructor" is not a question.
- **The recommendation copies a well-known product** and nothing in this project argues otherwise.
- **It asks the user to approve work, not to decide anything.** "Does this section hold?", "Confirm the framing?", "Approve these calls?" are reviews, and the review happens once, on the spec.
- **A wrong answer is fixed in one later task** without migrating data, retraining users or breaking a contract.

## The signs of a real direction question

- **Who may do or see something** splits reasonable products: an uploader-only removal against anyone in the project.
- **It changes what exists afterwards**: making comments editable, keeping or purging history, a new kind of record.
- **Money, promises or people outside the team** are involved: refunds, notifications to customers, a public API.
- **It contradicts or changes a system-plan decision.** Always asked, worded by what it changes for a person.
