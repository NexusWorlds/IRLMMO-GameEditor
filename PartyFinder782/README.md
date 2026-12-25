# GameServer 782

Install on the GameServer PC from 780 or 781. This includes the roaming queue changes in 781. Back up the database and use a restart window. Extract to a separate folder and open PowerShell there.

    .\Install-PartyFinder.ps1
    .\Install-PartyFinder.ps1 -Apply -RebuildApi

Preview checks source versions. The installer backs up changed sources and runs Release builds and filtered regression tests before rebuilding the API and Admin. Failed build or tests restore changed sources. Check Docker logs if deployment or the build 782 readiness check fails.

## Live verification

* Start solo at Santa and add an assistant. Check the original timer and the change from 1/5 to 2/5. Add and remove another assistant, leave the village, and invite another human. Confirm the new player gets a role prompt. Assistants count as seats and never confirm.
* Repeat from the Tavern Wanted Board. Try one player plus four assistants and two players plus three assistants. Use eligible classes and a tank and healer for the Factory. A full party can match immediately.
* Verify a pending invitation delays AI completion, a revoked guide or closed destination blocks entry, and cancelling removes the ticket. Each dungeon retains its capacity and assistant limits.
* No client, map, or editor update required. A previously cancelled ticket needs a fresh queue request.
