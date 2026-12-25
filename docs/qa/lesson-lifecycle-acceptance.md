# Lesson lifecycle acceptance checklist

This is the operational acceptance runbook for the scheduling, attendance, cardex, invoicing, and payment flow. Run it against a disposable test branch/database, never production data.

## Test fixtures

Prepare:
- One active branch and one Education Manager account scoped to it.
- One active teacher with the instrument enabled, an active classroom, and at least three future availability slots.
- One student in the same branch with an active assignment in `AwaitingFirstSession`, a positive session fee, and a fully paid initial-assignment invoice.
- A second active assignment with one completed session and its per-session invoice paid, to exercise subsequent scheduling.
- A student under 18 with an active parent account if parent notification delivery is being checked.

All timestamps should be future-dated in Asia/Tehran. Use separate fixture slots for cancellation, rescheduling, and closure tests.

## A. First lesson scheduling

1. Sign in as Education Manager and open the lesson scheduling calendar.
2. Confirm the eligible assignment appears in the queue.
3. Select an available slot for the assigned teacher and schedule it.
4. Verify one scheduled lesson and one open cardex were created.
5. Verify the availability slot is booked against that lesson and cannot be selected again.
6. Verify persistent notifications exist for the student, active parents, and teacher.
7. Try scheduling the same assignment again; the API must reject the duplicate scheduled lesson.

## B. Conflict prevention

Use separate slots to test each conflict:
- Same teacher, overlapping time.
- Same student, overlapping time.
- Same classroom, overlapping time.
- An approved, incomplete intake visit overlapping the proposed slot.
- A placement session overlapping the proposed slot.
- A branch closure covering the proposed local Tehran date.

The calendar should label blocked availability appropriately. The scheduling and rescheduling APIs must reject the conflicting slot even if a client submits its ID directly.

## C. Attendance and lesson completion

1. Sign in as the assigned teacher and open the scheduled lesson.
2. Record attendance as Present or Late with both actual check-in and check-out timestamps.
3. Verify check-out earlier than check-in is rejected.
4. Try completing the lesson without attendance, without either timestamp, and with Absent status; each attempt must be rejected.
5. Complete the lesson with valid attendance.
6. Verify the session status becomes Completed and the cardex remains Open for the teacher's educational notes.
7. For the first paid session, verify the assignment advances from AwaitingFirstSession to Active and the existing initial invoice is linked to the cardex; no second tuition invoice is created.
8. For a subsequent session, verify exactly one invoice is created for the session fee, linked to the cardex, and a persistent invoice-ready notification is created for the student and active parents.
9. Verify a repeated completion request cannot create a duplicate invoice.

## D. Cardex controls

1. Add lesson content, evaluation, practice feedback, and permitted attachments while the cardex is Open.
2. Complete the cardex and verify editing controls are no longer available.
3. Try reopening it as a teacher; the request must be forbidden.
4. Reopen it as an authorized Education Manager with a reason when no invoice is linked; verify the audit entry contains the reason and actor.
5. Try reopening a cardex linked to an invoice; the request must be rejected until Finance resolves the invoice independently.
6. Verify cancelled and absent sessions do not expose teacher attachment edit controls.

## E. Per-session payment and receipt review

1. Confirm the subsequent-session invoice is visible in the student's profile.
2. Submit one receipt and verify it appears in the Finance pending-receipts queue.
3. Try submitting another receipt for the same invoice while one is pending; it must be rejected.
4. Reject a receipt with a reason. Verify the reason is visible to the student and active parents and a persistent rejection notification is present.
5. Submit a corrected receipt and approve it as Finance.
6. Verify the invoice becomes Paid, the approval notification is created, and the next lesson can now be scheduled.
7. Verify a teacher cannot approve, reject, or otherwise change payment state.

## F. Cancellation and rescheduling

Run these as separate scenarios with separate scheduled lessons.

Cancellation:
1. Cancel a future Scheduled lesson as Education Manager with a non-empty reason.
2. Verify the lesson is Cancelled, its availability slot is released, the reason is in cardex audit history, and student/parent/teacher notifications exist.
3. Verify a teacher cannot cancel and a cancelled session cannot be edited or completed.

Rescheduling:
1. Move a future Scheduled lesson to another future slot belonging to the same teacher.
2. Verify the old slot is released, the new slot is reserved, and the lesson's date, time, and classroom are updated.
3. Verify the audit includes old/new schedule and reason, and notifications are sent to the student, active parents, and teacher.
4. Verify a started lesson, a lesson with check-in, and any non-Scheduled lesson cannot be rescheduled.

## G. Calendar and responsive checks

- Confirm month, week, day, and agenda views show Jalali dates and Saturday-first weeks.
- Confirm teacher and manager calendars show the same lesson, placement, intake-visit, availability, and closure records allowed by their permissions.
- Confirm filters do not alter the underlying daily capacity calculation.
- Confirm the selected-day summary and event details remain usable on a narrow mobile viewport.
- Confirm cancelled lessons remain visible as historical events and are not presented as available lessons.

## Evidence to record

For each scenario, record the test branch, fixture IDs, request/response status, resulting session/cardex/invoice/transaction states, notification recipients, and screenshots of the manager, teacher, and student views. Do not include OTPs, access tokens, or real personal data in test evidence.
