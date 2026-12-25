using IRLMMO.Authoring;
using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal static class AdventureJournalStore
{
    internal static void Schema(IrlmmoDbContext db)=>db.Database.ExecuteSqlRaw("""
        CREATE TABLE IF NOT EXISTS adventure_journal(
          character_id uuid NOT NULL, map_id text NOT NULL, page_id text NOT NULL,
          preview boolean NOT NULL, discovered timestamptz NOT NULL DEFAULT now(),
          book text NOT NULL, chapter integer NOT NULL, title text NOT NULL,
          source text NOT NULL, passage text NOT NULL,
          PRIMARY KEY(character_id,map_id,page_id,preview))
        """);

    internal sealed class Page {
        public string Id {get;set;}="";
        public string Book {get;set;}="";
        public int Order {get;set;}
        public string Title {get;set;}="";
        public string Source {get;set;}="";
        public string Passage {get;set;}="";
    }

    // Archive the text when discovered. Reading old pages never needs an active map or asset pack.
    internal static Task<List<Page>> ReadAsync(IrlmmoDbContext db,Guid character,CancellationToken ct)=>
        db.Database.SqlQuery<Page>($"""
          SELECT map_id || ':' || page_id || CASE WHEN preview THEN ':staff' ELSE ':live' END AS "Id",
            book || CASE WHEN preview THEN ' (staff)' ELSE '' END AS "Book",
            chapter AS "Order", title AS "Title", source AS "Source", passage AS "Passage"
          FROM adventure_journal WHERE character_id={character}
          ORDER BY discovered DESC,map_id,page_id
          """).ToListAsync(ct);

    internal static async Task<bool> RecordAsync(IrlmmoDbContext db,Guid character,string map,MapStory page,bool preview,CancellationToken ct)=>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
          INSERT INTO adventure_journal(character_id,map_id,page_id,preview,book,chapter,title,source,passage)
          VALUES({character},{map},{page.Id},{preview},{page.Book},{page.Order},{page.Title},{page.Source},{page.Passage})
          ON CONFLICT DO NOTHING
          """,ct)==1;
}

internal sealed partial class TestDungeonRun
{
    private HashSet<(Guid Viewer,bool Preview,string Page)>? recordedStories;
    internal string? StoryNotice {get;set;}

    // Called inside the existing instance gate after access and movement checks.
    internal async Task DiscoverStoriesAsync(IrlmmoDbContext db,bool preview,CancellationToken ct){
        if(layout.Map.Stories is not {Length:>0} stories||Viewer==Guid.Empty)return;
        recordedStories??=[];
        int count=0;
        foreach(var p in stories){
            var key=(Viewer,preview,p.Id);
            if(recordedStories.Contains(key)||!p.Matches(Position.X,Position.Y,Completed,
                progress.Activated.Contains,Open.Contains,Defeated.Contains))continue;
            if(await AdventureJournalStore.RecordAsync(db,Viewer,layout.Map.Id,p,preview,ct)){
                count++;
                StoryNotice="Journal · "+p.Cue;
            }
            recordedStories.Add(key);
        }
        if(count>1)StoryNotice=$"Adventure Journal · {count} new pages";
    }
}
