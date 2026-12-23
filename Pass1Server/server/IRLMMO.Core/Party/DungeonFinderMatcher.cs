namespace IRLMMO.Core.Party;

public sealed record DungeonFinderTicket(
    Guid OwnerId, Guid? PartyId, DateTimeOffset QueuedAt, string? SelectedDungeonId,
    IReadOnlyList<string> EligibleDungeons, IReadOnlyList<GroupFinderCandidate> Members,
    Guid[]? AssistantIds = null, string? WaitingReason = null, string? DungeonType = null)
{
    public IEnumerable<string> Choices => SelectedDungeonId is null ? EligibleDungeons
        : EligibleDungeons.Where(id => id == SelectedDungeonId);

    public IEnumerable<Guid> HumanIds() => Members.Select(member => member.CharacterId)
        .Where(id => AssistantIds?.Contains(id) != true);

    public DungeonFinderTicket FollowParty(Guid owner, Guid? partyId, GroupFinderCandidate[] humans,
        DungeonFinderAssistant[] assistants, string[] unlocked, string? waitingReason)
    {
        var members = humans.Concat(assistants.Select(assistant => assistant.Candidate())).ToArray();
        var ids = assistants.Select(assistant => assistant.Id).ToArray();
        if (OwnerId == owner && PartyId == partyId && WaitingReason == waitingReason && Members.SequenceEqual(members)
            && (AssistantIds ?? []).SequenceEqual(ids) && EligibleDungeons.SequenceEqual(unlocked))
            return this;
        return this with { OwnerId = owner, PartyId = partyId, Members = members, AssistantIds = ids,
            EligibleDungeons = unlocked, WaitingReason = waitingReason };
    }
}

public sealed record DungeonFinderMatch(string DungeonId, IReadOnlyList<DungeonFinderTicket> Tickets);

public static partial class DungeonFinderMatcher
{
    public const int PartySize = 5;
    private static readonly GroupFinderRole[] Balanced =
        [GroupFinderRole.Tank, GroupFinderRole.Healer, GroupFinderRole.Support, GroupFinderRole.Damage, GroupFinderRole.Damage];
    private static readonly GroupFinderRole[] WithoutSupport =
        [GroupFinderRole.Tank, GroupFinderRole.Healer, GroupFinderRole.Damage, GroupFinderRole.Damage, GroupFinderRole.Damage];

    public static DungeonFinderMatch? Find(IEnumerable<DungeonFinderTicket> waiting)
    {
        var tickets = waiting.Where(ticket => ticket.WaitingReason is null && ticket.Members.Count is > 0 and <= PartySize)
            .OrderBy(ticket => ticket.QueuedAt).ThenBy(ticket => ticket.OwnerId).ToArray();
        var premades = tickets.Where(ticket => ticket.Members.Count == PartySize && ticket.Choices.Any()).ToArray();
        var fullHumans = premades.FirstOrDefault(ticket => (ticket.AssistantIds?.Length ?? 0) == 0);
        if (fullHumans is not null) return FullPremadeMatch(fullHumans);

        var premade = premades.FirstOrDefault();
        var dungeons = (premade?.Choices ?? tickets.SelectMany(ticket => ticket.Choices)).Distinct(StringComparer.Ordinal).ToArray();
        Random.Shared.Shuffle(dungeons);
        DungeonFinderMatch? best = null;
        var fewestAssistants = int.MaxValue;
        var bestAge = DateTimeOffset.MaxValue;
        var usesSupport = false;
        foreach (var roles in new[] { Balanced, WithoutSupport })
        {
            foreach (var dungeon in dungeons)
            {
                var roster = FindForDungeon(tickets.Where(ticket => ticket.Choices.Contains(dungeon)), roles, premade?.OwnerId);
                if (roster is null) continue;
                var age = roster.Tickets[0].QueuedAt;
                if (roster.Assistants > fewestAssistants ||
                    roster.Assistants == fewestAssistants && (usesSupport && roles != Balanced || age >= bestAge))
                    continue;
                best = new(dungeon, roster.Tickets);
                fewestAssistants = roster.Assistants;
                bestAge = age;
                usesSupport = roles == Balanced;
            }
        }

        // A full premade can still travel with any role mix. Give an eligible human
        // replacement the seat first if the finder can assemble a complete group.
        if (premade is null) return best;
        if (best is not null && fewestAssistants < premade.AssistantIds!.Length) return best;
        return FullPremadeMatch(premade);
    }

    private static DungeonFinderMatch FullPremadeMatch(DungeonFinderTicket ticket)
    {
        var choices = ticket.Choices.ToArray();
        return new(choices[Random.Shared.Next(choices.Length)], [ticket]);
    }

    private sealed record Fill(DungeonFinderTicket[] Tickets, int Assistants);

    private static Fill? FindForDungeon(IEnumerable<DungeonFinderTicket> tickets, GroupFinderRole[] seats, Guid? requiredOwner)
    {
        // Track whether a full premade is included when looking for replacements for it.
        var states = new Dictionary<(int Seats, bool HasRequired), Fill> { [(0, requiredOwner is null)] = new([], 0) };
        var full = (1 << seats.Length) - 1;
        foreach (var ticket in tickets)
        {
            var previousStates = states.ToArray();
            foreach (var variant in WithOptionalAssistants(ticket))
            {
                foreach (var (state, existing) in previousStates)
                {
                    foreach (var fit in AddParty(variant.Members, seats, state.Seats, 0).Distinct())
                    {
                        var assistants = existing.Assistants + (variant.AssistantIds?.Length ?? 0);
                        var age = existing.Tickets.FirstOrDefault()?.QueuedAt ?? variant.QueuedAt;
                        var key = (fit, state.HasRequired || variant.OwnerId == requiredOwner);
                        if (states.TryGetValue(key, out var previous) && (assistants > previous.Assistants
                            || assistants == previous.Assistants && age >= previous.Tickets[0].QueuedAt))
                            continue;
                        states[key] = new([.. existing.Tickets, variant], assistants);
                    }
                }
            }
        }
        return states.GetValueOrDefault((full, true));
    }

    private static IEnumerable<DungeonFinderTicket> WithOptionalAssistants(DungeonFinderTicket ticket)
    {
        yield return ticket;
        if (ticket.AssistantIds is not { Length: > 0 } ids) yield break;
        for (var mask = (1 << ids.Length) - 2; mask >= 0; mask--)
        {
            var retained = ids.Where((_, index) => (mask & (1 << index)) != 0).ToArray();
            var members = ticket.Members.Where(member => !ids.Contains(member.CharacterId)
                || retained.Contains(member.CharacterId)).ToArray();
            if (members.Length > 0) yield return ticket with { Members = members, AssistantIds = retained };
        }
    }

    private static IEnumerable<int> AddParty(IReadOnlyList<GroupFinderCandidate> members, GroupFinderRole[] seats,
        int occupied, int index)
    {
        if (index == members.Count)
        {
            yield return occupied;
            yield break;
        }
        var member = members[index];
        for (var seat = 0; seat < seats.Length; seat++)
        {
            var bit = 1 << seat;
            if ((occupied & bit) != 0 || (seats[seat] != member.PreferredRole && seats[seat] != member.SecondaryRole))
                continue;
            foreach (var fit in AddParty(members, seats, occupied | bit, index + 1))
                yield return fit;
        }
    }
}
