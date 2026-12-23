const fs=require("fs"),crypto=require("crypto"),path=require("path");
const home=__dirname,editor=path.dirname(home),out=process.argv[2],source=process.argv[3];
const read=f=>fs.readFileSync(f,'utf8').replace(/^\uFEFF/,'').replace(/\r/g,'');
const json=f=>JSON.parse(read(f));
const save=(f,s)=>{fs.mkdirSync(path.dirname(f),{recursive:true});fs.writeFileSync(f,s)};
const hash=s=>crypto.createHash('sha256').update(s.trimEnd()).digest('hex').toUpperCase();
const files={},manifest=[],api='server/IRLMMO.Api/Endpoints/';
function get(k,added=false){
 if(!files[k])files[k]=added?{s:'',before:['new']}:{s:read(path.join(source,k)),before:[]};
 return files[k]
}
function edit(k,pairs){
 let f=get(k);f.before.push(hash(f.s));
 for(let [a,b] of pairs){
 if(f.s.split(a).length!==2)throw Error(k+': missing/duplicate '+a.slice(0,80));
 f.s=f.s.replace(a,()=>b)
 }
}
for(let [dir,add] of [['AdventureServer',['AdventureSeats','AdventureTravel']],['AdventureDailyServer',['AdventureHandIn']]]){
 let dirPath=path.join(editor,dir);
 let edits=json(dirPath+'/Edits.json'),pins=json(dirPath+'/Baseline.json');
 for(let key of new Set(edits.map(e=>e.file))){
 let k=api+key+'.cs';
 if(hash(get(k).s)!==pins[key])throw Error("base revision "+key);
 edit(k,edits.filter(e=>e.file===key).map(e=>[e.before,e.after]));
 }
 for(let key of add)get(api+key+'.cs',true).s=read(dirPath+'/'+key+'.cs');
}
for(let [k,f] of Object.entries(files)){
 const latest=read(path.join(process.argv[4],k));
 if(latest.trimEnd()!==f.s.trimEnd()){f.before.push(hash(f.s));f.s=latest}
}
for(let [k,pairs] of Object.entries(json(home+'/Edits.json'))){
 // Record the installed 732 finder as an accepted source for the Social entry patch.
 if(k===api+'DungeonFinderEndpoints.cs'){edit(k,pairs.slice(0,5));edit(k,pairs.slice(5))}
 else edit(k,pairs)
}
for(let k of fs.readdirSync(home+'/Source',{recursive:true}).filter(f=>f.endsWith('.cs')))get(k.replaceAll('\\','/'),true).s=read(home+'/Source/'+k);
for(const [file,pairs] of Object.entries(json(home+'/VisitorEdits.json')))edit(api+file,pairs);
for(const [file,pairs] of Object.entries(json(home+'/RouteEdits.json')))edit(api+file,pairs);
for(const [file,pairs] of Object.entries(json(home+'/MarketEdits.json')))edit(api+file,pairs);
for(const [file,pairs] of Object.entries(json(home+'/Bellbreaker/Edits.json')))edit(file,pairs);
get('server/IRLMMO.Tests/KragthornTests.cs',true).s=read(home+'/Bellbreaker/KragthornTests.cs');
const draft=json(editor+'/Docs/Frostlight/Frostlight-732.draft.json');
const items=draft.working.items.filter(i=>i.id.startsWith('frostlight.'));
if(items.length!==4)throw Error('Expected four items');
let q=t=>"'"+t.replaceAll("'","''")+"'";
const sql="INSERT INTO item_definitions (id,name,description,item_type,category,icon_key,equipment_slot_type,minimum_class_level,avatar_overrides,rarity,stack_limit,is_unique,binding_rule,base_stats,is_tradeable,vendor_purchase_value,vendor_resale_basis_points,is_enabled,created_at,updated_at) VALUES\n"+
items.map(i=>"("+[i.id,i.name,i.description,i.server.itemType,i.category,i.iconKey].map(q).join(',')+",null,1,'{}',"+q(i.server.rarity)+","+i.maximumStack+",false,'unbound','{}',false,NULL,0,true,now(),now())").join(',\n')+" ON CONFLICT (id) DO NOTHING;\n"+
"DO $items$ BEGIN IF (SELECT count(*) FROM item_definitions WHERE id IN ("+items.map(i=>q(i.id)).join(',')+") AND is_enabled AND item_type='crafting_material' AND stack_limit>=1 AND NOT is_tradeable)<>4 THEN RAISE EXCEPTION 'Review existing Frostlight materials before enabling the market'; END IF; END; $items$;";
const migration=files['server/IRLMMO.Infrastructure/Data/Migrations/FrostlightMigration.cs'];
migration.s=migration.s.replace('INSERT INTO ability_definitions',()=>sql+'\n\nINSERT INTO ability_definitions');
// The 732 and original 733 packages used a zero purchase price for five unsold items.
migration.before.push("3385F2089E07A3BE3F057CF7437AAA8FAD64CC598367461A345FA5339CDCB09A");
if(migration.s.split("'{}',false,NULL,0,true,now(),now()").length!==6 || migration.s.includes("'{}',false,0,0,true,now(),now()"))
 throw Error('Expected NULL vendor purchase prices for three reagents, idol and Pip');
for(let [k,f] of Object.entries(files)){
 let s=f.s.trimEnd()+'\n';
 if(s.split('\n').length>701||Buffer.byteLength(s)>50000)console.warn("Size",k,s.split('\n').length,Buffer.byteLength(s));
 save(out+'/Files/'+k,s);
 manifest.push({path:k,before:f.before,after:hash(s)});
}
for(let k of ['Install-Frostlight.ps1','README.md','Verify-Frostlight.ps1'])if(fs.existsSync(home+'/'+k))save(out+'/'+k,read(home+'/'+k));
save(out+'/Daily/Test-Daily.ps1',read(editor+'/AdventureDailyServer/Test-Daily.ps1'));
let check=read(editor+'/AdventureDailyServer/FrostlightClaimCheck.cs').replace('village.Stage="Test";',`village.Stage="Test";
        var prior=Frostlight.Schedule;
        var pack=Path.Combine(Path.GetDirectoryName(Environment.GetEnvironmentVariable("IRLMMO_DAILY_FIXTURE"))!,"..","frostlight.season.zip");
        var closed=SeasonPublication.Parse(File.ReadAllBytes(pack));
        Assert.False(closed.Info.Enabled);
        Assert.True(closed.Info.StaffOnly);
        Frostlight.Schedule=new(true,false,null,null);`).replace('finally { WorldObjectiveCatalog', 'finally { Frostlight.Schedule=prior; WorldObjectiveCatalog')
.replace('var id=await SeedAsync(db,now);',`var id=await SeedAsync(db,now);
            var fight=Guid.NewGuid();
            foreach(var raid in new[]{fight,fight,Guid.NewGuid()}){
                await FrostlightWallet.StageWins(db,raid,[id],now,default);
                await db.SaveChangesAsync();
            }
            var wallet=await db.CharacterCurrencyBalances.SingleAsync(x=>x.CharacterId==id&&x.CurrencyType==Frostlight.Currency);
            Assert.Equal(35L,wallet.Balance);
            FrostlightWallet.Stage(db,wallet,-10,Guid.NewGuid(),Frostlight.Market,"gifts",now);
            await db.SaveChangesAsync();
            Frostlight.Schedule=closed.Calendar;
            Assert.False(Frostlight.Active(now));
            db.ChangeTracker.Clear();
            Frostlight.Schedule=new(true,false,null,null);
            Assert.True(Frostlight.Active(now.AddYears(1)));
            Assert.Equal(25L,await db.CharacterCurrencyBalances.Where(x=>x.CharacterId==id&&x.CurrencyType==Frostlight.Currency).Select(x=>x.Balance).SingleAsync());
            Assert.Equal(10,WorldBossLootTable.ProfileFor(Frostlight.Key).StandardWeapons.Count);
            Assert.Equal("pip",WorldBossLootTable.CompanionForCage(Frostlight.Cage,"consumable","pet_cage"));`);
check=check.replace('PublishedDungeonCatalog.Activate([village]);',`var maps=Path.GetDirectoryName(Environment.GetEnvironmentVariable("IRLMMO_DAILY_FIXTURE"))!;
        var forest=PublishedDungeonCatalog.Parse(File.ReadAllBytes(Path.Combine(maps,"frostlight_forest.zip")));
        var market=PublishedDungeonCatalog.Parse(File.ReadAllBytes(Path.Combine(maps,"frostlight_market_preview.zip")));
        forest.Stage=market.Stage="Test";
        PublishedDungeon[] linkedMaps=[village,forest,market];
        PublishedDungeonCatalog.Activate(linkedMaps);`)
.replace('Assert.Equal(2,run.DailyView!.Count);',`Assert.Equal(2,run.DailyView!.Count);
            var hostiles=forest.Layout.Map.Objects.Where(o=>o.IsHostileEnemy).ToArray();
            Assert.Equal(9,hostiles.Length);
            Assert.All(hostiles,o=>Assert.True(o.Interactable));
            int links=0;
            foreach(var source in linkedMaps)
            foreach(var route in source.Layout.Markers.Values.Where(m=>m.Passage?.ToMap!=null))
            {
                var target=linkedMaps.Single(m=>m.Id==route.Passage!.ToMap);
                var back=target.Layout.Markers[route.Passage!.Landing];
                Assert.Equal(source.Id,back.Passage!.ToMap);
                Assert.Equal(route.Id,back.Passage.Landing);
                var visitor=new TestDungeonRun(source.Layout);
                visitor.Land(route.Cell);
                visitor.UpdateExploration(now,[visitor]);
                Assert.True(visitor.CanCross(route));
                var arrivals=new List<TestDungeonLayout.Cell>();
                for(int i=0;i<5;i++) Assert.True(new TestDungeonRun(target.Layout).FindLanding(back.Cell,arrivals));
                Assert.Equal(5,arrivals.Distinct().Count());
                links++;
            }
            Assert.Equal(4,links);
            var exit=layout.Map.Exit;
            run.Land(new TestDungeonLayout.Cell(exit.X,exit.Y+1));
            Assert.True(run.Step(0,-1,now));
            Assert.False(run.Completed);
            var trip=new TestDungeonRun(forest.Layout);
            await trip.RefreshLinkedObjective(services,id,layout,"enter",now,default);
            Assert.True(trip.WorldTasks.ContainsKey(q.Key));
            Assert.Null(trip.DailyView);`)
.replace('Assert.True(run.DailyView!.Claimed);',`Assert.True(run.DailyView!.Claimed);
            await trip.RefreshLinkedObjective(services,id,layout,"enter",now,default);
            Assert.False(trip.WorldTasks.ContainsKey(q.Key));`);
check=check.replace('var run=new TestDungeonRun(layout);',`const string giftKey="item.home.furniture.frostlight_gifts";
            if(!await db.ItemDefinitions.AnyAsync(i=>i.Id==giftKey)){
                db.ItemDefinitions.Add(new ItemDefinitionEntity{ Id=giftKey,Name="Wrapped Gifts",Category="furniture",
                    ItemType="crafting_material",IsEnabled=true,StackLimit=1,CreatedAt=now,UpdatedAt=now});
                await db.SaveChangesAsync();
            }
            var customer=await db.Characters.SingleAsync(c=>c.Id==id);
            var browse=await FrostlightShop.Visit(db,services,customer,"winter:shop",now,default);
            var vendor=System.Text.Json.JsonSerializer.SerializeToElement(browse).GetProperty("catalogue");
            Assert.Equal(25L,vendor.GetProperty("tokenBalance").GetInt64());
            Assert.False(vendor.GetProperty("canSell").GetBoolean());
            var offer=vendor.GetProperty("offers").EnumerateArray().Single(i=>i.GetProperty("itemDefinitionId").GetString()==giftKey);
            Assert.Equal("Tokens",offer.GetProperty("currencyType").GetString());
            Assert.Equal(10,offer.GetProperty("unitPrice").GetInt32());
            Assert.StartsWith("winter:order:gifts:",offer.GetProperty("offerVersionToken").GetString()!);
            var run=new TestDungeonRun(layout);`);
save(out+'/Daily/FrostlightClaimCheck.cs',check);
for(let k of ['frostlight.season.zip','frostlight.season.json'])save(out+'/'+k,fs.readFileSync(editor+'/Docs/Frostlight/732/'+k));
for(let map of draft.dungeons.dungeons)save(out+'/Maps/'+map.id+'.zip',fs.readFileSync(editor+'/Docs/Frostlight/737/'+map.id+'.zip'));
save(out+'/Manifest.json',JSON.stringify(manifest,null,2));
console.log('Built',manifest.length,'files and',draft.dungeons.dungeons.length,'maps');
