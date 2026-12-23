using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace IRLMMO.Infrastructure.Chat;

// Opaque room keys keep the existing indoor chat channel, moderation, opt-outs and history.
public readonly record struct DungeonChatSeat(Guid User,Guid Session,Guid Room)
{
    public bool Matches(Guid user,Guid session)=>User==user&&Session==session;
}
public static class DungeonChatScope
{
    public static Func<Guid[],CancellationToken,Task<Dictionary<Guid,DungeonChatSeat>>>? Snapshot {get;set;}
    internal static Task<Dictionary<Guid,DungeonChatSeat>> Read(Guid[] characters,CancellationToken ct)=>
        Snapshot?.Invoke(characters,ct)??Task.FromResult(new Dictionary<Guid,DungeonChatSeat>());
    internal static bool Accept(IReadOnlyDictionary<Guid,DungeonChatSeat> seats,Guid room,Guid user,Guid character,Guid session)=>
        seats.TryGetValue(character,out var seat)&&seat.Matches(user,session)&&seat.Room==room;
}
