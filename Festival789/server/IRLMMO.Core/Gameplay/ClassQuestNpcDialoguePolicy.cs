namespace IRLMMO.Core.Gameplay;

public enum ClassQuestDialogueAction
{
    None,
    GrantObjective,
    TurnInObjective
}

public sealed record ClassQuestDialogueResolution(
    bool Success,
    string? ErrorCode,
    string? ErrorMessage,
    ClassQuestDialogueAction Action,
    NpcDialogueNodeDefinition? Node)
{
    public static ClassQuestDialogueResolution Resolved(
        NpcDialogueNodeDefinition node,
        ClassQuestDialogueAction action = ClassQuestDialogueAction.None) =>
        new(true, null, null, action, node);

    public static ClassQuestDialogueResolution Rejected(string code, string message) =>
        new(false, code, message, ClassQuestDialogueAction.None, null);
}

/// <summary>
/// Objective-aware dialogue for active-class story quests. This reuses the
/// existing objective grant/progress/claim transaction; it is presentation only.
/// </summary>
public static class ClassQuestNpcDialoguePolicy
{
    public static ClassQuestDialogueResolution Resolve(
        WorldObjectiveDefinition definition,
        string? objectiveStatus,
        int progressCurrent,
        int progressRequired,
        string? dialogueId,
        string? choiceId)
    {
        var status = NormalizeStatus(objectiveStatus);
        var prefix = definition.Key;
        var currentNode = string.IsNullOrWhiteSpace(dialogueId) ? RootNodeId(status, prefix) : dialogueId.Trim();
        var choice = string.IsNullOrWhiteSpace(choiceId) ? null : choiceId.Trim();

        if (choice is null) return ClassQuestDialogueResolution.Resolved(BuildRoot(definition, status, progressCurrent, progressRequired));
        if (choice == $"{prefix}_goodbye")
        {
            return ClassQuestDialogueResolution.Resolved(new NpcDialogueNodeDefinition(
                $"{prefix}_goodbye_result",
                definition.Key == WorldObjectiveCatalog.FestivalInvitationKey
                    ? InvitationLine(p=>p.Goodbye) : "The trail will still be here when you return.",
                Array.Empty<NpcDialogueChoiceDefinition>(),
                CloseDialogue: true));
        }
        if (choice == $"{prefix}_accept" && currentNode == $"{prefix}_offer" && status is "not_granted" or "active" or "completed")
        {
            return ClassQuestDialogueResolution.Resolved(
                new NpcDialogueNodeDefinition($"{prefix}_accepted", string.Empty, Array.Empty<NpcDialogueChoiceDefinition>()),
                ClassQuestDialogueAction.GrantObjective);
        }
        if (definition.Key != WorldObjectiveCatalog.FestivalInvitationKey && choice == $"{prefix}_turn_in" && currentNode == $"{prefix}_ready" && status is "completed" or "claimed")
        {
            return ClassQuestDialogueResolution.Resolved(
                new NpcDialogueNodeDefinition($"{prefix}_turned_in", string.Empty, Array.Empty<NpcDialogueChoiceDefinition>()),
                ClassQuestDialogueAction.TurnInObjective);
        }
        return ClassQuestDialogueResolution.Rejected("npc_dialogue_choice_invalid", "That quest dialogue choice is no longer available.");
    }

    public static NpcDialogueNodeDefinition BuildGrantResult(WorldObjectiveDefinition definition, string status, int current, int required, bool replay)
    {
        if (definition.Key == WorldObjectiveCatalog.FestivalInvitationKey && !replay && NormalizeStatus(status)=="active")
            return new($"{definition.Key}_active",InvitationLine(p=>p.Accepted),[new($"{definition.Key}_goodbye",InvitationLine(p=>p.Leave))]);
        if (definition.Key == WorldObjectiveCatalog.FestivalInvitationKey || definition.TargetKind == CombatTraining.TargetKind)
            return BuildRoot(definition, NormalizeStatus(status), current, required);

        if (IsDarkKnightObjective(definition))
        {
            return BuildDarkKnightRoot(definition, NormalizeStatus(status), current, required);
        }

        var kind = QuestKind(definition);
        return string.Equals(status, "completed", StringComparison.OrdinalIgnoreCase)
            ? new NpcDialogueNodeDefinition(
                $"{definition.Key}_ready",
                replay ? $"Your completed {kind} is already recorded ({current}/{required})." : $"The {kind} is complete ({current}/{required}). Return for your reward.",
                [new($"{definition.Key}_turn_in", $"Complete the {kind}"), new($"{definition.Key}_goodbye", "Not yet")])
            : new NpcDialogueNodeDefinition(
                $"{definition.Key}_active",
                replay ? $"The {kind} is already tracked ({current}/{required})." : $"The {kind} is now tracked. Current progress: {current}/{required}.",
                [new($"{definition.Key}_goodbye", "I'll begin")]);
    }

    public static NpcDialogueNodeDefinition BuildTurnInResult(WorldObjectiveDefinition definition, ObjectiveClaimRewardSnapshot? reward, bool replay)
    {
        if (IsDarkKnightObjective(definition))
        {
            return BuildDarkKnightTurnInResult(definition, replay);
        }

        var grantedBear = string.Equals(reward?.ClassCompanionGrantId, HunterCompanionStatePolicy.BearId, StringComparison.OrdinalIgnoreCase);
        var isNecromancerRemains = string.Equals(definition.Key, NecromancerUnlockContentPolicy.RemainsObjectiveKey, StringComparison.OrdinalIgnoreCase);
        var isWarlockEssence = string.Equals(definition.Key, WarlockUnlockContentPolicy.EssenceObjectiveKey, StringComparison.OrdinalIgnoreCase);
        var isWarlockWeakPoints = string.Equals(definition.Key, WarlockUnlockContentPolicy.WeakPointsObjectiveKey, StringComparison.OrdinalIgnoreCase);
        var isWarlockFinal = string.Equals(definition.Key, WarlockUnlockContentPolicy.FinalObjectiveKey, StringComparison.OrdinalIgnoreCase);
        return new NpcDialogueNodeDefinition(
            $"{definition.Key}_turned_in",
            replay
                ? "Your quest reward is already recorded."
                : definition.CompletionDialogue ?? (grantedBear
                    ? "You have learned to carry another life through the fight. The Bear will now answer your Hunter's call."
                    : isNecromancerRemains
                        ? "Veyra accepts the Ritual Remains without disturbing the fallen. The first boundary is crossed. The four bindings are now required for the ritual."
                        : isWarlockEssence
                            ? "Veyra draws the eight Veil Essence into a single reusable Veilbound Stone. The next lesson is not about raising the dead, but calling something living from beyond the Veil."
                            : isWarlockWeakPoints
                                ? "Veyra takes the three Demon Blood and reforges the reusable stone into a Greater Veilbound Stone. Something stronger can now answer the call."
                                : isWarlockFinal
                                    ? "The demon yielded instead of breaking. Veyra consumes the Greater Veilbound Stone to seal the binding. The creature that answered is now your first bound demon, and the Warlock path is yours."
                                    : $"The {QuestKind(definition)} is complete and its reward has been recorded."),
            Array.Empty<NpcDialogueChoiceDefinition>(),
            CloseDialogue: true);
    }

    private static string InvitationLine(Func<IRLMMO.Authoring.QuestLines,string> select)
    {
        var book=WorldObjectiveCatalog.FestivalContent;
        const string key=WorldObjectiveCatalog.FestivalInvitationKey;
        return book.Text(key,select(book.Pages[key]));
    }

    private static NpcDialogueNodeDefinition BuildRoot(WorldObjectiveDefinition definition, string status, int current, int required)
    {
        if (definition.Key == WorldObjectiveCatalog.FestivalInvitationKey)
        {
            var book=WorldObjectiveCatalog.FestivalContent;
            var key=definition.Key;
            var page=book.Pages[key];
            string Line(string value)=>book.Text(key,value,current,required);
            return status switch {
                "claimed"=>new($"{key}_claimed",Line(page.Replay),[new($"{key}_goodbye",Line(page.Leave))]),
                "completed"=>new($"{key}_active",Line(page.Reminder),[new($"{key}_goodbye",Line(page.ReturnReply))]),
                "active"=>new($"{key}_active",Line(page.Progress),[new($"{key}_goodbye",Line(page.Leave))]),
                _=>new($"{key}_offer",Line(page.Offer),[new($"{key}_accept",Line(page.Accept)),new($"{key}_goodbye",Line(page.Decline))])
            };
        }
        if (IsDarkKnightObjective(definition))
        {
            return BuildDarkKnightRoot(definition, status, current, required);
        }

        if (string.Equals(definition.Key, WorldObjectiveCatalog.HunterBondKey, StringComparison.OrdinalIgnoreCase))
        {
            return status switch
            {
                "active" => new NpcDialogueNodeDefinition($"{definition.Key}_active", $"Your class-quest progress is {current}/{required}. Keep Hunter active and continue the trial.", [new($"{definition.Key}_goodbye", "I'll continue")]),
                "completed" => new NpcDialogueNodeDefinition($"{definition.Key}_ready", $"You have completed the Hunter trial ({current}/{required}). Are you ready to form the bond?", [new($"{definition.Key}_turn_in", "Form the Bear bond"), new($"{definition.Key}_goodbye", "Not yet")]),
                "claimed" => new NpcDialogueNodeDefinition($"{definition.Key}_claimed", "Your first Hunter bond is already established. A companion is not equipment; keep it alive and it will carry the fight with you.", [new($"{definition.Key}_goodbye", "Goodbye")]),
                _ => new NpcDialogueNodeDefinition($"{definition.Key}_offer", definition.Description, [new($"{definition.Key}_accept", "Accept A Hunter's Bond"), new($"{definition.Key}_goodbye", "Not now")])
            };
        }

        if (string.Equals(definition.Key, NecromancerUnlockContentPolicy.RemainsObjectiveKey, StringComparison.OrdinalIgnoreCase))
        {
            return status switch
            {
                "active" => new NpcDialogueNodeDefinition($"{definition.Key}_active", $"The Veil has not yielded what the ritual needs ({current}/{required}). Survive an eligible Party victory where another participating Party member falls at the end.", [new($"{definition.Key}_goodbye", "I'll watch the Veil")]),
                "completed" => new NpcDialogueNodeDefinition($"{definition.Key}_ready", "You carry what the encounter left behind. No body was taken, and no spirit was bound. Give me the Ritual Remains and we can prepare the four bindings.", [new($"{definition.Key}_turn_in", "Give Veyra the Ritual Remains"), new($"{definition.Key}_goodbye", "Not yet")]),
                "claimed" => new NpcDialogueNodeDefinition($"{definition.Key}_claimed", "The first boundary is already crossed. Now the ritual needs one binding from each of the four crafting disciplines.", [new($"{definition.Key}_goodbye", "Show me the bindings")]),
                _ => new NpcDialogueNodeDefinition($"{definition.Key}_offer", definition.Description, [new($"{definition.Key}_accept", "Study the darker path"), new($"{definition.Key}_goodbye", "Not now")])
            };
        }


        if (string.Equals(definition.Key, WarlockUnlockContentPolicy.EssenceObjectiveKey, StringComparison.OrdinalIgnoreCase))
        {
            return status switch
            {
                "active" => new NpcDialogueNodeDefinition($"{definition.Key}_active", $"Veil Essence gathered: {current}/{required}. Defeat monsters until the stone has enough essence to hold a summoning pattern.", [new($"{definition.Key}_goodbye", "I'll gather the essence")]),
                "completed" => new NpcDialogueNodeDefinition($"{definition.Key}_ready", "You have gathered enough Veil Essence. Give all eight to Veyra so she can bind them into a summoning stone.", [new($"{definition.Key}_turn_in", "Give Veyra the Veil Essence"), new($"{definition.Key}_goodbye", "Not yet")]),
                "claimed" => new NpcDialogueNodeDefinition($"{definition.Key}_claimed", "The Veilbound Stone is already formed. The road weak points are the next lesson.", [new($"{definition.Key}_goodbye", "Show me the weak points")]),
                _ => new NpcDialogueNodeDefinition($"{definition.Key}_offer", definition.Description, [new($"{definition.Key}_accept", "Study the deeper Veil"), new($"{definition.Key}_goodbye", "Not now")])
            };
        }

        if (string.Equals(definition.Key, WarlockUnlockContentPolicy.WeakPointsObjectiveKey, StringComparison.OrdinalIgnoreCase))
        {
            return status switch
            {
                "active" => new NpcDialogueNodeDefinition($"{definition.Key}_active", $"Veil weak points subdued: {current}/{required}. Find unfinished road weak points, approach with Necromancer active, and use the reusable Veilbound Stone. A failed summon can be attempted again at the same point.", [new($"{definition.Key}_goodbye", "I'll continue")]),
                "completed" => new NpcDialogueNodeDefinition($"{definition.Key}_ready", "Three Demon Wolves have been subdued. Return the reusable Veilbound Stone and all three Demon Blood so Veyra can strengthen the summoning pattern.", [new($"{definition.Key}_turn_in", "Strengthen the stone"), new($"{definition.Key}_goodbye", "Not yet")]),
                "claimed" => new NpcDialogueNodeDefinition($"{definition.Key}_claimed", "The Greater Veilbound Stone is ready. The final call will bind the demon that answers instead of merely driving it back.", [new($"{definition.Key}_goodbye", "I'm ready for the final lesson")]),
                _ => new NpcDialogueNodeDefinition($"{definition.Key}_offer", definition.Description, [new($"{definition.Key}_accept", "Find the weak points"), new($"{definition.Key}_goodbye", "Not now")])
            };
        }

        if (string.Equals(definition.Key, WarlockUnlockContentPolicy.FinalObjectiveKey, StringComparison.OrdinalIgnoreCase))
        {
            return status switch
            {
                "active" => new NpcDialogueNodeDefinition($"{definition.Key}_active", "Use the Greater Veilbound Stone from a valid world location and defeat the stronger demon that answers. If the binding fails, the stone remains yours and you may try again.", [new($"{definition.Key}_goodbye", "I'll make the final call")]),
                "completed" => new NpcDialogueNodeDefinition($"{definition.Key}_ready", "The demon has yielded to your strength. Return the Greater Veilbound Stone to Veyra so she can seal the binding and teach you the Warlock path.", [new($"{definition.Key}_turn_in", "Seal the binding"), new($"{definition.Key}_goodbye", "Not yet")]),
                "claimed" => new NpcDialogueNodeDefinition($"{definition.Key}_claimed", "The binding is complete. Your demon answers your Warlock's call now; learn to command it without letting the pact consume you.", [new($"{definition.Key}_goodbye", "Goodbye")]),
                _ => new NpcDialogueNodeDefinition($"{definition.Key}_offer", definition.Description, [new($"{definition.Key}_accept", "Make the final call"), new($"{definition.Key}_goodbye", "Not yet")])
            };
        }

        return status switch
        {
            "active" => new NpcDialogueNodeDefinition($"{definition.Key}_active",
                definition.TargetKind == CombatTraining.TargetKind ? definition.Description : $"{definition.Title} progress: {current}/{required}.",
                [new($"{definition.Key}_goodbye", "I'll continue")]),
            "completed" => new NpcDialogueNodeDefinition($"{definition.Key}_ready", $"{definition.Title} is complete ({current}/{required}).", [new($"{definition.Key}_turn_in", $"Complete the {QuestKind(definition)}"), new($"{definition.Key}_goodbye", "Not yet")]),
            "claimed" => new NpcDialogueNodeDefinition($"{definition.Key}_claimed", $"{definition.Title} is already complete.", [new($"{definition.Key}_goodbye", "Goodbye")]),
            _ => new NpcDialogueNodeDefinition($"{definition.Key}_offer", definition.Description, [new($"{definition.Key}_accept", $"Accept {definition.Title}"), new($"{definition.Key}_goodbye", "Not now")])
        };
    }

    private static string QuestKind(WorldObjectiveDefinition definition) =>
        !string.IsNullOrWhiteSpace(definition.RequiredClassId)
        || definition.Category.StartsWith("class_", StringComparison.OrdinalIgnoreCase)
            ? "class quest"
            : "quest";

    private static string RootNodeId(string status, string prefix) => status switch
    {
        "active" => $"{prefix}_active",
        "completed" => $"{prefix}_ready",
        "claimed" => $"{prefix}_claimed",
        _ => $"{prefix}_offer"
    };

    private static bool IsDarkKnightObjective(WorldObjectiveDefinition definition) =>
        DarkKnightUnlockContentPolicy.ObjectiveKeys.Contains(definition.Key, StringComparer.OrdinalIgnoreCase)
        && !string.Equals(definition.Key, DarkKnightUnlockContentPolicy.LastOathObjectiveKey, StringComparison.OrdinalIgnoreCase);

    private static NpcDialogueNodeDefinition BuildDarkKnightRoot(
        WorldObjectiveDefinition definition,
        string status,
        int current,
        int required)
    {
        var goodbye = new NpcDialogueChoiceDefinition($"{definition.Key}_goodbye", "Not yet");
        if (string.Equals(definition.Key, DarkKnightUnlockContentPolicy.AnOathUnmadeObjectiveKey, StringComparison.OrdinalIgnoreCase))
        {
            return status switch
            {
                "completed" => new NpcDialogueNodeDefinition($"{definition.Key}_ready",
                    "The Fractured Oathstone answered because you chose to listen. Vael does not ask whether the choice is virtuous. He asks whether it is yours. Give him the fragment and take the first Oathless Ember.",
                    [new($"{definition.Key}_turn_in", "Give Vael the Fractured Oathstone"), goodbye]),
                "claimed" => new NpcDialogueNodeDefinition($"{definition.Key}_claimed",
                    "The first oath is already broken. You are not learning evil; you are learning to stop depending on sacred permission for power.",
                    [new($"{definition.Key}_goodbye", "Continue")]),
                "active" => new NpcDialogueNodeDefinition($"{definition.Key}_active",
                    $"The Fractured Oathstone is still required ({current}/{required}). Commune with the Blackened Oathstone again if Vael needs to be re-anchored beside you.",
                    [new($"{definition.Key}_goodbye", "I'll continue")]),
                _ => new NpcDialogueNodeDefinition($"{definition.Key}_offer", definition.Description,
                    [new($"{definition.Key}_accept", "Accept Vael's test"), goodbye])
            };
        }

        if (string.Equals(definition.Key, DarkKnightUnlockContentPolicy.CorruptionMadeFleshObjectiveKey, StringComparison.OrdinalIgnoreCase))
        {
            return status switch
            {
                "active" => new NpcDialogueNodeDefinition($"{definition.Key}_active",
                    $"Bring Vael {DarkKnightUnlockContentPolicy.CorruptedBloodRequiredQuantity} Corrupted Blood, {DarkKnightUnlockContentPolicy.WitheredBoneFragmentsRequiredQuantity} Withered Bone Fragments, and {DarkKnightUnlockContentPolicy.ShadowbloomPetalsRequiredQuantity} Shadowbloom Petals. Corruption lives in blood, death, rot, and memory; stop recoiling from the evidence.",
                    [new($"{definition.Key}_goodbye", "I'll gather them")]),
                "completed" => new NpcDialogueNodeDefinition($"{definition.Key}_ready",
                    "Blood, bone, and Shadowbloom are all here. Vael can now give you the Formula: Blackened Tempering Core.",
                    [new($"{definition.Key}_turn_in", "Give Vael the materials"), goodbye]),
                "claimed" => new NpcDialogueNodeDefinition($"{definition.Key}_claimed",
                    "You have the formula. The next lesson is not merely touching corruption, but making ordinary iron survive it.",
                    [new($"{definition.Key}_goodbye", "Show me how")]),
                _ => new NpcDialogueNodeDefinition($"{definition.Key}_offer", definition.Description,
                    [new($"{definition.Key}_accept", "Touch corruption directly"), goodbye])
            };
        }

        if (string.Equals(definition.Key, DarkKnightUnlockContentPolicy.BlackenTheIronObjectiveKey, StringComparison.OrdinalIgnoreCase))
        {
            return status switch
            {
                "active" => new NpcDialogueNodeDefinition($"{definition.Key}_active",
                    $"Craft one Blackened Tempering Core from the formula, {DarkKnightUnlockContentPolicy.TemperingCoreIronBars} Iron Bars, {DarkKnightUnlockContentPolicy.TemperingCoreCoal} Coal, {DarkKnightUnlockContentPolicy.TemperingCoreCorruptedBlood} Corrupted Blood, {DarkKnightUnlockContentPolicy.TemperingCoreWitheredBoneFragments} Withered Bone Fragments, and {DarkKnightUnlockContentPolicy.TemperingCoreShadowbloomPetals} Shadowbloom Petals.",
                    [new($"{definition.Key}_goodbye", "I'll blacken the iron")]),
                "completed" => new NpcDialogueNodeDefinition($"{definition.Key}_ready",
                    "The Blackened Tempering Core is stable. Give it to Vael. It is not armor yet; it is what will let the armor and weapon survive what you are becoming.",
                    [new($"{definition.Key}_turn_in", "Surrender the tempering core"), goodbye]),
                "claimed" => new NpcDialogueNodeDefinition($"{definition.Key}_claimed",
                    "Vael is holding the core for the final forging. Take the Brand of First Corruption and prove that the corruption answers you rather than the reverse.",
                    [new($"{definition.Key}_goodbye", "I'm ready")]),
                _ => new NpcDialogueNodeDefinition($"{definition.Key}_offer", definition.Description,
                    [new($"{definition.Key}_accept", "Forge the tempering core"), goodbye])
            };
        }

        if (string.Equals(definition.Key, DarkKnightUnlockContentPolicy.FirstCorruptionObjectiveKey, StringComparison.OrdinalIgnoreCase))
        {
            return status switch
            {
                "active" => new NpcDialogueNodeDefinition($"{definition.Key}_active",
                    $"Controlled corruptions: {current}/{required}. The Brand is a restricted trial action, not your future combat kit. {DarkKnightUnlockContentPolicy.MentorControlLine}",
                    [new($"{definition.Key}_goodbye", "I'll keep control")]),
                "completed" => new NpcDialogueNodeDefinition($"{definition.Key}_ready",
                    $"All {DarkKnightUnlockContentPolicy.FirstCorruptionRequiredCount} corruptions were controlled. Vael will take the temporary Brand and give you the Sigil of the Oathless.",
                    [new($"{definition.Key}_turn_in", "Complete the First Corruption"), goodbye]),
                "claimed" => new NpcDialogueNodeDefinition($"{definition.Key}_claimed",
                    "The Sigil records control, not devotion. The final proof is whether cost and pain make you surrender that control.",
                    [new($"{definition.Key}_goodbye", "Continue")]),
                _ => new NpcDialogueNodeDefinition($"{definition.Key}_offer", definition.Description,
                    [new($"{definition.Key}_accept", "Take the Brand"), goodbye])
            };
        }

        if (string.Equals(definition.Key, DarkKnightUnlockContentPolicy.DebtInBloodObjectiveKey, StringComparison.OrdinalIgnoreCase))
        {
            return status switch
            {
                "active" when current < DarkKnightUnlockContentPolicy.DebtInBloodOrdinaryVictoryCount => new NpcDialogueNodeDefinition($"{definition.Key}_active",
                    $"Blood Debt victories: {current}/{required}. Defeat five qualifying enemies under the rite. Vael will allow the Oath-Eater only after the fifth.",
                    [new($"{definition.Key}_goodbye", "I'll pay the debt")]),
                "active" => new NpcDialogueNodeDefinition($"{definition.Key}_active",
                    "Five qualifying enemies have fallen. The sixth must be the elite Oath-Eater. Summon it through Vael's trial and finish the debt.",
                    [new($"{definition.Key}_goodbye", "Summon the Oath-Eater")]),
                "completed" => new NpcDialogueNodeDefinition($"{definition.Key}_ready",
                    "The Oath-Eater was the sixth and final enemy. Vael has no more lesson to hide behind. Claim the Unbound Oath Sigil.",
                    [new($"{definition.Key}_turn_in", "Claim the Unbound Oath Sigil"), goodbye]),
                "claimed" => new NpcDialogueNodeDefinition($"{definition.Key}_claimed",
                    "The debt is paid. Bring the surviving ritual pieces to Vael for The Last Oath.",
                    [new($"{definition.Key}_goodbye", "Finish it")]),
                _ => new NpcDialogueNodeDefinition($"{definition.Key}_offer", definition.Description,
                    [new($"{definition.Key}_accept", "Accept the Blood Debt"), goodbye])
            };
        }

        return new NpcDialogueNodeDefinition($"{definition.Key}_{status}", definition.Description,
            [new($"{definition.Key}_goodbye", "Goodbye")]);
    }

    private static NpcDialogueNodeDefinition BuildDarkKnightTurnInResult(WorldObjectiveDefinition definition, bool replay)
    {
        var text = replay
            ? "Vael has already recorded this step of the Oathless path."
            : definition.Key switch
            {
                DarkKnightUnlockContentPolicy.AnOathUnmadeObjectiveKey => "Vael takes the Fractured Oathstone and leaves you an Oathless Ember. Intent, not virtue, opened this path.",
                DarkKnightUnlockContentPolicy.CorruptionMadeFleshObjectiveKey => "Vael accepts the blood, bone, and Shadowbloom and gives you the Formula: Blackened Tempering Core. You have stopped pretending corruption is somewhere else.",
                DarkKnightUnlockContentPolicy.BlackenTheIronObjectiveKey => "Vael keeps the Blackened Tempering Core for the final forging and gives you the temporary Brand of First Corruption.",
                DarkKnightUnlockContentPolicy.FirstCorruptionObjectiveKey => $"Four controlled corruptions are enough. Vael consumes the temporary Brand and gives you the Sigil of the Oathless. {DarkKnightUnlockContentPolicy.MentorControlLine}",
                DarkKnightUnlockContentPolicy.DebtInBloodObjectiveKey => "Five qualifying enemies and the Oath-Eater as the sixth settled the Blood Debt. Vael gives you the Unbound Oath Sigil.",
                _ => "Vael records the completed trial."
            };
        return new NpcDialogueNodeDefinition($"{definition.Key}_turned_in", text, Array.Empty<NpcDialogueChoiceDefinition>(), CloseDialogue: true);
    }

    private static string NormalizeStatus(string? status) => status?.Trim().ToLowerInvariant() switch
    {
        "active" => "active",
        "completed" => "completed",
        "claimed" => "claimed",
        _ => "not_granted"
    };
}
