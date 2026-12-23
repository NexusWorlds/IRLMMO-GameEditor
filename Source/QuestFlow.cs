using System.Collections.ObjectModel;
using System.Globalization;

namespace IRLMMO.GameEditor;

public sealed record GraphPosition(double X, double Y);
public sealed record QuestFlowConnection(string From, string To);

internal enum QuestStepKind { Offer, Condition, Objective, TurnIn, Reward }

internal sealed record QuestStep(string Id, QuestStepKind Kind, ContentRule? Rule = null);

internal static class QuestFlow
{
    public const string Offer = "offer";
    public const string TurnIn = "turn_in";

    public static List<QuestStep> Steps(Quest quest) =>
        [new(Offer, QuestStepKind.Offer),
         .. Rules(quest, QuestStepKind.Condition), .. Rules(quest, QuestStepKind.Objective),
         new(TurnIn, QuestStepKind.TurnIn),
         .. Rules(quest, QuestStepKind.Reward)];

    public static IEnumerable<QuestFlowConnection> Connections(Quest quest)
    {
        if (quest.Flow is not null)
            return quest.Flow;

        var stages = Steps(quest).GroupBy(step => step.Kind).Select(group => group.ToArray()).ToArray();
        return stages.Zip(stages.Skip(1)).SelectMany(pair => pair.First.SelectMany(from =>
            pair.Second.Select(to => new QuestFlowConnection(from.Id, to.Id))));
    }

    public static string? Connect(Quest quest, string from, string to)
    {
        var steps = Steps(quest);
        var source = steps.FirstOrDefault(step => step.Id == from);
        var target = steps.FirstOrDefault(step => step.Id == to);
        if (source is null || target is null || !IsAllowed(source, target))
            return "Connect quest bubbles in progression order.";

        var links = Connections(quest).ToArray();
        if (links.Any(edge => edge.From == from && edge.To == to))
            return null;
        if (Reachable(links, to).Contains(from))
            return "That connection would create a loop in the quest.";

        Materialize(quest).Add(new(from, to));
        return null;
    }

    public static void Disconnect(Quest quest, string from, string to) =>
        Materialize(quest).RemoveAll(link => link.From == from && link.To == to);

    public static string AddRule(Quest quest, QuestStepKind kind)
    {
        var starterKind = kind switch
        {
            QuestStepKind.Condition => "minLevel",
            QuestStepKind.Objective => "collectItem",
            _ => "item"
        };
        var list = RuleList(quest, kind);
        var rule = new ContentRule { Kind = starterKind, FlowId = "step_" + Guid.NewGuid().ToString("N")[..12] };

        list.Add(rule);
        return RuleId(rule, kind, list.Count - 1);
    }

    public static Dictionary<string, string> DeleteRule(Quest quest, QuestStep step)
    {
        if (step.Rule is null)
            return [];

        var list = RuleList(quest, step.Kind);
        var oldIds = list.ToDictionary(rule => rule, rule => RuleId(rule, step.Kind, list.IndexOf(rule)));
        quest.Flow?.RemoveAll(link => link.From == step.Id || link.To == step.Id);
        list.Remove(step.Rule);
        return list.Select((rule, index) => (Old: oldIds[rule], New: RuleId(rule, step.Kind, index)))
            .Where(pair => pair.Old != pair.New).ToDictionary(pair => pair.Old, pair => pair.New, StringComparer.Ordinal);
    }

    public static IEnumerable<string> Validate(Quest quest)
    {
        if (quest.Flow is null)
            yield break;

        var steps = Steps(quest);
        var byId = new Dictionary<string, QuestStep>(StringComparer.Ordinal);
        foreach (var step in steps)
        {
            if (!byId.TryAdd(step.Id, step))
            {
                yield return $"Quest {quest.Id} repeats a flow step ID ({step.Id}).";
                yield break;
            }
        }

        var links = new HashSet<QuestFlowConnection>();
        foreach (var link in quest.Flow)
        {
            if (!byId.TryGetValue(link.From, out var from) || !byId.TryGetValue(link.To, out var to))
                yield return $"Quest {quest.Id} contains a flow link to a missing step ({link.From} → {link.To}).";
            else if (!IsAllowed(from, to))
                yield return $"Quest {quest.Id} contains a flow link out of progression order ({link.From} → {link.To}).";
            if (!links.Add(link))
                yield return $"Quest {quest.Id} repeats a flow link ({link.From} → {link.To}).";
        }

        var reached = Reachable(links, Offer);
        foreach (var step in steps)
        {
            if (!reached.Contains(step.Id))
                yield return $"Quest {quest.Id} has an unconnected step ({step.Kind}, {step.Id}).";
            if (links.Where(link => link.From == step.Id).Any(link => Reachable(links, link.To).Contains(step.Id)))
                yield return $"Quest {quest.Id} contains a flow loop at {step.Id}.";
        }
    }

    private static HashSet<string> Reachable(IEnumerable<QuestFlowConnection> links, string start)
    {
        var outgoing = links.ToLookup(link => link.From, link => link.To);
        var reached = new HashSet<string>(StringComparer.Ordinal) { start };
        var queue = new Queue<string>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var step))
        {
            foreach (var next in outgoing[step])
                if (reached.Add(next))
                    queue.Enqueue(next);
        }
        return reached;
    }

    private static bool IsAllowed(QuestStep from, QuestStep to) =>
        from.Id != to.Id && from.Kind <= to.Kind && to.Kind != QuestStepKind.Offer &&
        (from.Kind < QuestStepKind.TurnIn ? to.Kind <= QuestStepKind.TurnIn : to.Kind >= QuestStepKind.Reward);

    private static List<QuestFlowConnection> Materialize(Quest quest)
    {
        if (quest.Flow is not null)
            return quest.Flow;

        quest.Flow = Connections(quest).ToList();
        foreach (var step in Steps(quest))
        {
            if (step.Rule is not null)
                step.Rule.FlowId = step.Id;
        }
        return quest.Flow;
    }

    private static IEnumerable<QuestStep> Rules(Quest quest, QuestStepKind kind) =>
        RuleList(quest, kind).Select((rule, index) => new QuestStep(RuleId(rule, kind, index), kind, rule));

    private static string RuleId(ContentRule rule, QuestStepKind kind, int index) =>
        rule.FlowId ?? kind.ToString().ToLowerInvariant() + "_" + index.ToString(CultureInfo.InvariantCulture);

    private static ObservableCollection<ContentRule> RuleList(Quest quest, QuestStepKind kind) => kind switch
    {
        QuestStepKind.Condition => quest.Conditions,
        QuestStepKind.Objective => quest.Objectives,
        QuestStepKind.Reward => quest.Rewards,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}
