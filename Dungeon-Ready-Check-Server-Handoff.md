# Dungeon party confirmation for Android 718 and Windows 0.0.127

Implement in the current GameServer checkout. The client workspace only has historical server patch sources. This contract is for the party that queues together. Run replacement offers keep their existing separate acceptance flow.

## Diagnose the original 5/5 stall first

Reproduce with two humans and three AI in [Test] Test Dungeon (draft 22b80187df0b45a3be5b26e6b01b8cbf). Check live published rules against the draft. Hard, five seats, one tank, one healer, one support, two damage, up to four AI. Check both characters' test permissions, authentication, unlocks, availability and heartbeat. Inspect the preferred and actual eligible roles of each human, each fixed assistant role, role-to-flag conversion and the policy match. Check readiness blockers, run creation, travel delivery to **each** human and their run enter calls. Log the actual blocker on transitions. Avoid logging credentials. The timer and party size alone do not identify a cause.

## Reproduction against the historical matcher

Ran the archived Pass1Server DungeonFinderMatcher.cs and DungeonPolicyMatcher.cs unchanged in an isolated .NET 9 harness, with the archived PartyPolicy.Hard() and stand-ins for missing role and candidate data types. One ticket with five members, the last 5 minus human count marked as assistants, one eligible dungeon, no waiting reason. No live account or network involved.

| Humans plus AI | Roles | Legacy policy null | Hard policy |
| --- | --- | --- | --- |
| 2+3, 3+2, 4+1, 5+0 | Five damage | Matched | No match |
| 2+3, 3+2, 4+1, 5+0 | Damage, damage, tank, support, healer | Matched | Matched |

Find() already has FullPremadeMatch(), including a fallback for AI parties. SelectPolicy() routes only null policies through Find(). For a configured policy it calls FillSeats(), which tests **every** member against the role mask and drops states when no role fits. This bypasses the legacy premade exception. Verify the live implementation. Compare both an off-template and a balanced group before and after fixing it. Avoid routing all policies through the legacy hard-coded five-seat path because editor capacities vary.

## Premade rule takes priority over role composition

In the older DungeonFinderEndpoints.ChangeAsync the existing role command returns View unchanged for queued members. Candidate falls back to class preferences, and MatchAsync can skip groups silently. Check for hard role validation of premade seats in both matching and run creation. Fix the premade rule independently so existing clients benefit even before enabling consent.

* A party arriving together, including its existing AI, keeps every seat. **Never reject, delay, replace a member or disable an otherwise eligible start because a premade fails the dungeon role template.** Five DPS can enter. Two humans and three AI already at 5/5 need zero recruited seats. After human consent and normal non-role entry checks, start without calling the strict role matcher. Keep existing capacity, difficulty access, AI limits, unlocks and minimum headcount rules.
* Apply the role template only to seats the finder recruits. For partial premades, credit existing roles against targets, allow surplus roles, then recruit for outstanding needs up to the number of open seats. Never require more missing roles than vacancies. Keep the existing flexible role rules. Preserve the normal role matcher for a group assembled entirely by LFG. Apply this distinction on random selection, automatic match, manual start, backfill and final run validation.
* Surface actionable blockers in queue.waitingReason such as access or unavailable players. Only give a missing role reason when actively recruiting an open seat. Never claim a full premade needs a role change. Confirming a class role expresses a preference, independent of composition.

## Wire format

Keep GET and POST /api/game/dungeon-finder and the existing response shape. Include this personalized object for **every** queued human, including the leader and already confirmed members, on every status and change reply until assignment, cancellation or a distinct backfill offer.

```json
{
  "queue": {
    "dungeon": "[Test] Test Dungeon",
    "partySize": 5,
    "maximum": 5,
    "queuedAt": "2026-12-20T20:11:00Z",
    "canStart": false,
    "waitingReason": null,
    "readyCheck": {
      "id": "opaque-ticket-generation",
      "leader": false,
      "confirmed": false,
      "roles": ["damage", "healer"],
      "role": "damage",
      "ready": 1,
      "total": 2
    }
  }
}
```

ready and total count humans only. leader, confirmed, roles and role describe the authenticated caller. Send class-eligible roles using tank, healer, support, damage. Keep the id stable across individual confirmations and role edits. Issue a new id on new queue, roster or eligibility change. Carry forward still-valid confirmations on roster changes. Return the current status to the caller after each action. Accept existing nullable dungeonId, dungeonType and offerId fields.

```json
{"action":"ready","readyCheckId":"opaque-ticket-generation","role":"healer"}
```

```json
{"action":"declineReady","readyCheckId":"opaque-ticket-generation","role":null}
```

* Queueing confirms the leader's selected role. Each other human must explicitly confirm, even with one eligible role. AI never confirm. Allow ready again for a role change, including the leader. Allow these commands away from the board. Validate caller, membership, current ticket id, phase and class eligibility under the same lock as matching. Reject stale requests, including a late decline after assignment. Duplicate confirmations must never increment counts twice.
* declineReady removes only the requesting nonleader from the party and ticket using normal party cleanup. Re-evaluate the remaining party. Never convert this into the existing leave (cancel queue) or decline (backfill) action. Closing the prompt sends nothing. Expire disconnected groups with a visible reason and no involuntary party removal.
* Gate every automatic match, manual start and backfill selection on all humans being confirmed. Re-run the policy matcher after each change. Keep canStart false while anyone is pending. Assign a single run atomically and return top-level travel.runId for every human until each enters via the existing /run endpoint. Never rely on the leader polling for others.
* Deploy compatible clients and Finder layout before enabling. Gate mixed old builds with a clear update message. With readyCheck absent both clients retain the legacy flow.

## Regression cases

Test solo plus AI and each of 2, 3, 4 and 5 humans filled to five with AI. Include all-DPS and no-healer full premades, four DPS recruiting one missing role, and normal LFG assembly. Verify no assignment before the final human, no AI prompt, one shared run regardless of premade roles, reconnect after confirmation, changing roles, one decline, requeue with stale requests, simultaneous responses, expired or cancelled ticket, restricted test access, early start, random queue and existing backfill offers. Test Android leading Windows and the reverse.
