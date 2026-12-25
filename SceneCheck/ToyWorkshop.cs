using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Text.Json;
using System.IO.Compression;
using IRLMMO.GameEditor;
using Cell=IRLMMO.GameEditor.DungeonCell;
using Layer=IRLMMO.GameEditor.DungeonLayer;
using Kind=IRLMMO.GameEditor.DungeonObjectKind;
using static System.Math;

internal partial class SceneCheck
{
    // Standalone fixture, like FrostlightVillage. No MainWindow, draft, server or live asset store.
    static void ToyWorkshop(string root)
    {
        string Out(string file)=>Path.Combine(root,file);
        Check(new[]{"Machines","Details","Production","Corruption","Approach"}.All(key=>File.Exists(Out("Sources/"+key+".png"))),"Use Docs/Frostlight/Workshop.");
        var json=new JsonSerializerOptions(JsonSerializerDefaults.Web){WriteIndented=true,DefaultIgnoreCondition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull};
        Directory.CreateDirectory(Out("Catalogue"));
        Directory.CreateDirectory(Out("Exports"));
        Directory.CreateDirectory(Out("Previews"));
        var images=new DungeonImages(Out("Builder/obj/atlas-cache"));
        const string file="ToyWorkshop@64x64.png";
        var motionFrames=WorkshopArt.Build(Out("Sources"),Out("Catalogue/"+file));
        var views=new List<DungeonCanvas>();
        var asset=images.Import(Out("Catalogue/"+file),64,64);
        var styles=WorkshopArt.Families();
        var sheet=new DungeonArtSheet("Workshop","Dungeon",asset.Name,file,64,64,asset.Columns,asset.Rows,asset.Sha256,
            styles.SelectMany(s=>s.Frames).Distinct().Order().ToArray()){Sequences=WorkshopArt.Sequences()};
        File.WriteAllText(Out("Catalogue/dungeon-art-sheets.json"),JsonSerializer.Serialize(new[]{sheet},json));
        File.WriteAllText(Out("Catalogue/dungeon-tile-families.json"),JsonSerializer.Serialize(new Dictionary<string,DungeonTileFamily[]>{{"Workshop/Dungeon",styles}},json));
        var library=new DungeonArtLibrary(Out("Catalogue"));
        Check(library.Sheets.Single().Asset.Id==asset.Id&&library.Sheets.Single().IsBaseArtwork,"Atlas identity or visibility changed");
        var families=library.Families(asset).ToArray();
        var wall=families.First(s=>s.SmartWall);
        var brushes=families.Select(s=>TerrainBrush.Create(asset,s)).OfType<TerrainBrush>().ToArray();
        var project=new DungeonProject();
        var world=ContentFiles.OpenSnapshot(Path.Combine(AppContext.BaseDirectory,"starter-content.json"));
        var log=new List<string>();
        void Log(string text){log.Add(text);Console.WriteLine(text);}
        Check(brushes.Length==7,"Expected five floors and two ice brushes.");
        Log($"Workshop • Game Editor {typeof(DungeonProject).Assembly.GetName().Version} • 64 px • {sheet.Frames.Length} indexed cells");
        Log($"Atlas SHA256 {asset.Sha256}");
        // Check the alpha footprint, including the antialiased shadow. No cargo
        // pixel should be able to cover a rail or the front roller in any phase.
        foreach(int index in new[]{WorkshopArt.Train,WorkshopArt.Parcel,WorkshopArt.Parcel+1,WorkshopArt.VerticalTrain}){
            var rgba=new int[64*64];
            images.Tile(asset,index)!.CopyPixels(rgba,256,0);
            Check(rgba.Any(pixel=>pixel!=0),"Empty cargo tile");
            for(int n=0;n<rgba.Length;n++)if((rgba[n]>>>24)>0){
                bool inside=index==WorkshopArt.VerticalTrain ? n%64 is >=8 and <56 : n/64<42;
                Check(inside,$"Cargo {index} touches the conveyor case at {n%64},{n/64}");
            }
        }
        foreach(int frame in WorkshopArt.Tread(4)){
            var rgba=new int[4096];
            images.Tile(asset,frame)!.CopyPixels(rgba,256,0);
            foreach(int x in new[]{2,3,4,5,6,7,56,57,58,59,60,61})
                Check(Enumerable.Range(1,63).All(y=>rgba[64*y+x]==rgba[x]),"Vertical rail interrupted");
        }
        Log("PASS unobstructed vertical rails across 16 phases and cargo clearance above horizontal rollers");
        void CheckMotion(DungeonDefinition map,Cell origin,int length,int cargo){
            bool vertical=cargo==WorkshopArt.VerticalTrain;
            int count=WorkshopArt.Period(cargo);
            var line=new int[64*64*length];
            var previous=new int[line.Length];
            var tile=new int[64*64];
            int crossings=0;
            var covers=new int[2][]{new int[4096],new int[4096]};
            var contacts=new int[2];
            for(int tick=0;tick<=count;tick++){
                int time=tick*WorkshopArt.Tick;
                for(int end=0;end<2;end++){
                    int n=end*(length-1);
                    var mount=origin.Offset(vertical?new(0,n):new(n,0));
                    var housing=map.Objects.Single(o=>o.Covers(o.Cell,mount));
                    var panel=housing.SpriteTiles!.Last();
                    images.Tile(asset,panel.Animation!.At(time,-1))!.CopyPixels(covers[end],256,0);
                }
                for(int j=0;j<length;j++){
                    var cell=origin.Offset(vertical?new(0,j):new(j,0));
                    var motion=map.GetTile(cell,Layer.Props)!.Animation!;
                    Check(motion.FrameMilliseconds==WorkshopArt.Tick&&motion.Frames.Length==count,"Cargo timing");
                    images.Tile(asset,motion.At(time,-1))!.CopyPixels(tile,256,0);
                    for(int k=0;k<4096;k++){
                        int across=vertical?k%64:k/64,along=j*64+(vertical?k/64:k%64);
                        line[along*64+across]=tile[k];
                        if((tile[k]>>>24)==0)continue;
                        Check(vertical?across>=8&&across<56:across<42,"Moving cargo covers rail");
                        if(along<6||along>=length*64-6){
                            int end=along<6?0:1;
                            Check((covers[end][k]>>>24)==255,$"Cargo leaks through machine {end} at {k%64},{k/64}");
                            contacts[end]++;
                        }
                    }
                }
                // Every RGBA pixel advances unmodified behind the machines,
                // including all tile boundaries and the final loop back to zero.
                if(tick>0){
                    int advance=64*WorkshopArt.Step;
                    Check(line.AsSpan(advance).SequenceEqual(previous.AsSpan(0,line.Length-advance)),"Cargo shifted or faded");
                    if(line.AsSpan(64*64*2,advance).ContainsAnyExcept(0))crossings++;
                }
                (line,previous)=(previous,line);
            }
            Check(crossings>0&&contacts.All(n=>n>0),"Cargo missed a machine");
        }
        static IEnumerable<Cell> Box(int x,int y,int w,int h)=>TerrainBrush.Cells(new(new(x,y),new(x+w-1,y+h-1)));
        void Brush(DungeonDefinition map,int index,IEnumerable<Cell> cells){
            var b=brushes[index];
            var stroke=new TerrainStroke(map,b,images,brushes,1,b.Fills,index==0?95:0,false,398);
            stroke.Add(cells);stroke.Commit(project);
        }
        // Exercise every normalized neighborhood, including concave corners and holes.
        var test=new DungeonDefinition{Width=80,Height=80};
        Brush(test,0,Box(0,0,80,80));
        var marks=new List<Cell>();
        for(int n=0;n<256;n++){
            var c=new Cell((n%16)*5+2,(n/16)*5+2);marks.Add(c);
            for(int i=0;i<8;i++)if((n&(1<<i))!=0)marks.Add(c.Offset(TerrainBrush.Directions[i]));
        }
        Brush(test,1,marks);
        for(int n=0;n<256;n++){
            var c=new Cell((n%16)*5+2,(n/16)*5+2);
            int k=32+Array.IndexOf(TerrainBrush.Masks,TerrainBrush.Normalize(n));
            Check(test.GetTile(c,Layer.FloorOverlay)?.Index==k,$"Mask {n} failed.");
        }
        Log("PASS 256 ice neighborhoods • 47 normalized transitions");
        var pixels=Enumerable.Range(32,47).ToDictionary(i=>i,i=>{
            var bytes=new int[64*64];
            images.Tile(asset,i)!.CopyPixels(bytes,64*4,0);
            return bytes;
        });
        var joins=0;
        foreach(var c in marks)for(int axis=1;axis<=2;axis++){
            var next=c.Offset(TerrainBrush.Directions[axis]);
            if(test.GetTile(next,Layer.FloorOverlay) is not {} adjacent)continue;
            var a=pixels[test.GetTile(c,Layer.FloorOverlay)!.Index];var b=pixels[adjacent.Index];
            for(int i=0;i<64;i++)
                Check(a[axis==1?64*i+63:4032+i]==b[axis==1?64*i:i],$"Ice seam {c} to {next}, sample {i}");
            joins++;
        }
        var erase=new TerrainStroke(test,brushes[1],images,brushes,1,brushes[1].Fills,0,true,398);
        erase.Add(marks);erase.Commit(project);
        Check(test.Tiles.All(t=>t.Layer==Layer.Floor),"Erasing ice must expose the original planks");
        Log($"PASS {joins} pixel-matched ice edges and erase down to original floor");
        var run=new DungeonDefinition{Width=48,Height=12};
        Brush(run,0,Box(0,0,48,12));
        DungeonSmartWalls.Paint(run,asset,wall,new(0,0),new(47,0));
        Check(run.Tiles.Count(t=>t.Layer==Layer.Walls)==96,"Long wall has a missing face");
        var strip=new DungeonCanvas{Dungeon=run,Playtest=new DungeonPlaytest(run,new(2,8)),Artwork=(_,i)=>images.Tile(asset,i)};
        strip.Measure(new Size(2340,612));strip.Arrange(new Rect(0,0,2340,612));strip.Fit();strip.InvalidateVisual();
        Shot(strip,2340,612,Out("Previews/04-Long-Run.png"));
        Log("PASS 48-tile wall with 48 faces over a 48 × 12 oak floor");
        var maps=new List<(string id,string name,int width,int height,int gate,Cell start,Cell[] perimeter)>{
            ("01","Toy Assembly Hall",41,32,20,new(20,29),[new(0,0),new(40,0),new(40,30),new(0,30)]),
            ("02","Abandoned Production Floor",53,39,12,new(42,36),[new(0,0),new(25,0),new(25,15),new(32,15),new(32,8),new(52,8),new(52,37),new(32,37),new(32,33),new(25,33),new(25,37),new(0,37)]),
            ("03","Frozen Heart",45,37,22,new(22,34),[new(0,0),new(44,0),new(44,35),new(0,35)]),
            ("00","Frostpeak Approach",35,31,17,new(17,28),[new(0,0),new(34,0),new(34,29),new(0,29)])};
        foreach(var (id,name,width,height,gate,start,outline) in maps){
            var map=new DungeonDefinition{Id="toy_prototype_"+id,Name=name,Width=width,Height=height,
                Entrance=start,Exit=new(gate,0),MinimumRecommendedLevel=1,MaximumRecommendedLevel=50,
                TargetMinutes=2,RecommendedPartySize=1,Description="Isolated workshop playtest. Pull both levers and reach the north gate."};
            project.Dungeons.Add(map);
            if(id=="00"){map.Zone=new();map.EventMap=true;}
            var trim=families.Where(f=>f.SmartWall).ElementAt(id switch{"00"=>1,"02"=>2,"03"=>3,_=>0});
            bool Inside(Cell c){
                bool inside=false;
                for(int i=0;i<outline.Length;i++){
                    var a=outline[i];var b=outline[(i+1)%outline.Length];
                    if((a.Y>c.Y)!=(b.Y>c.Y)&&a.X>c.X)inside=!inside;
                }
                return inside;
            }
            const int radius=5;
            bool Gap(Cell p)=>p.Y==0&&Abs(p.X-gate)<=radius||p.Y==height-2&&Abs(p.X-start.X)<=radius||
                id=="03"&&(p.X==0||p.X==width-1)&&p.Y is >=11 and <=22;
            for(int i=0;i<outline.Length;i++){
                var a=outline[i];var b=outline[(i+1)%outline.Length];
                foreach(var p in TerrainBrush.Stroke(a,b,1))if(!Gap(p))DungeonSmartWalls.Paint(map,asset,trim,p,p);
            }
            bool Floor(Cell c)=>Inside(c)||map.GetTile(c,Layer.Walls)!=null||
                (c.Y>=height-2&&Abs(c.X-start.X)<=radius)||(id=="03"&&c.X==width-1&&Abs(c.Y-17)<=radius);
            var cells=Box(0,0,width,height).Where(Floor).ToArray();
            Brush(map,0,cells);
            // Stabilize the randomized oak choice across processes and machines.
            var grain=new Random(2412+int.Parse(id));
            foreach(var c in cells)map.GetTile(c,Layer.Floor)!.Index=id switch{
                "00"=>(Abs(c.X-gate)<=radius+(c.Y>4&&(c.Y+2*c.X)%7<3?1:0)?552:528)+grain.Next(8),
                "02"=>536+grain.Next(8),"03"=>544+grain.Next(8),_=>grain.Next(5)*3+(c.X+2*c.Y)%3};
            void Paint(Cell p,Layer layer,int index,DungeonAnimation? animation=null,bool over=false){
                Check(map.Contains(p)&&map.GetTile(p,layer)==null,$"Overlap at {p} on {layer}");
                map.Paint(p,layer,new(){AssetId=asset.Id,Cell=p,Layer=layer,Index=index,Animation=animation,ShadowOverWalls=over});
            }
            foreach(var p in cells.Where(map.IsWalkable)){
                int hits=0;
                for(int i=0;i<4;i++)if(map.GetTile(p.Offset(TerrainBrush.Directions[i]),Layer.Walls)!=null)hits|=1<<i;
                if(hits!=0)Paint(p,Layer.Shadows,144+hits);
            }
            void Decor(int i,int x,int y){
                var (_,w,h)=WorkshopArt.Props[i];
                for(int j=0;j<h;j++)for(int k=0;k<w;k++){
                    Cell p=new(x+k,y+j);
                    Check(map.GetTile(p,Layer.Walls)!=null,$"Wall dressing off wall {p}");
                    Paint(p,Layer.Shadows,WorkshopArt.Part(i,k,j),over:true);
                }
            }
            var occupied=new HashSet<Cell>();
            void Stamp(int i,int x,int y,string? key=null){
                if(i==8){
                    var inlay=families.Single(f=>f.Name=="Inlaid cog");
                    for(int j=0;j<9;j++)Paint(new(x+j%3,y+j/3),Layer.FloorOverlay,inlay.Frames[j]);
                    return;
                }
                var (label,w,h)=i<12?WorkshopArt.Props[i]:(WorkshopArt.Extra[i-12].name,WorkshopArt.Extra[i-12].w,WorkshopArt.Extra[i-12].h);
                var parts=Box(0,0,w,h).Select(c=>{
                    int index=i<12?WorkshopArt.Part(i,c.X,c.Y):WorkshopArt.ExtraCell(i-12,c.X,c.Y);
                    return new DungeonSpriteTile(c,index,sheet.AnimationFor(index));
                }).ToArray();
                var kind=key=="gate"?Kind.Gate:i==9?Kind.Switch:Kind.Prop;
                if(kind==Kind.Gate){
                    int style=int.Parse(id);
                    var wings=Box(0,0,11,3).Where(p=>p.X<4||p.X>=7).Select(p=>new DungeonSpriteTile(p,880+3*style+p.Y));
                    parts=[..parts.Select(p=>p with{Offset=p.Offset.Offset(new(4,0))}),..wings];
                }
                var o=new DungeonObject{Kind=kind,Id=key??$"piece_{x}_{y}",Name=label,Cell=new(x,y),AssetId=asset.Id,SpriteIndex=parts[0].Index,
                    SpriteTiles=parts.Length>1?parts:null,BlocksMovement=i!=8,Interactable=i==9,
                    InteractionVisual=i switch{2 or 22 or 24=>new(){OpenClearsCollision=true,HideWhenOpen=true,Transition=DungeonTransition.SlideUp,DurationMilliseconds=500},
                        9=>new(){OpenAssetId=asset.Id,OpenSpriteIndex=79,Transition=DungeonTransition.Instant},_=>null}};
                foreach(var c in o.Footprint(o.Cell))
                    Check(occupied.Add(c)&&map.IsWalkable(c),$"{name} {label} collides at {c}");
                map.Objects.Add(o);
            }
            void Belt(int x,int y,int length,int cargo=0,int offset=24){
                bool vertical=cargo==WorkshopArt.VerticalTrain;
                for(int j=0;j<length;j++){
                    Cell c=new(x+(vertical?0:j),y+(vertical?j:0));
                    Check(map.IsWalkable(c)&&occupied.Add(c),"Belt collision "+c);
                    var tread=WorkshopArt.Tread((vertical?3:0)+(j==0?0:j==length-1?2:1));
                    map.Paint(c,Layer.FloorOverlay,new(){AssetId=asset.Id,Cell=c,Layer=Layer.FloorOverlay,Index=tread[0],
                        CollisionOverride=true,Animation=new DungeonAnimation(WorkshopArt.Tick,tread)});
                    if(cargo==0)continue;
                    var motion=WorkshopArt.Moving(cargo,j,offset,motionFrames);
                    Paint(c,Layer.Props,motion.Frames[0],motion);
                    if(j==0||j==length-1){
                        int side=(vertical?2:0)+(j==0?0:1);
                        var parts=WorkshopArt.MachineParts(side);
                        // The belt already owns collision. The crown extending
                        // above a horizontal drive is purely visual.
                        map.Objects.Add(new(){Kind=Kind.Prop,Id=$"drive_{c.X}_{c.Y}",Name=WorkshopArt.MachineName(side),
                            Cell=vertical?c:c.Offset(new(0,-1)),AssetId=asset.Id,SpriteIndex=parts[0].Index,
                            SpriteTiles=parts,BlocksMovement=false,Interactable=false});
                    }
                }
                if(cargo!=0)CheckMotion(map,new(x,y),length,cargo);
            }
            void Freeze(Func<int,int,bool> shape)=>Brush(map,id=="03"?6:1,cells.Where(c=>map.IsWalkable(c)&&shape(c.X,c.Y)));
            void Pipe(int x,int y,int w){
                for(int j=0;j<w;j++)Paint(new(x+j,y),Layer.Shadows,j==0?21:j==w-1?23:22,over:true);
            }
            if(id!="00"){Pipe(1,0,3);Pipe(2,height-2,5);}
            if(id is "01" or "03")Pipe(width-4,0,3);
            if(id=="01")Pipe(30,30,6);
            if(id=="02")Pipe(34,8,6);
            if(id=="03")Pipe(34,35,6);
            Stamp(id switch{"00"=>24,"03"=>22,_=>2},gate-radius,1,"gate");
            Decor(7,gate-6,1);Decor(7,gate+6,1);
            foreach(var (source,other) in new[]{("a","b"),("b","a")})
                map.Rules.Add(new(){Id="gate_"+source,Trigger=DungeonTrigger.Interact,SourceId=source,RequiredSwitchId=other,Action=DungeonAction.Open,TargetId="gate"});
            if(id=="00"){
                Freeze((x,y)=>x<8&&y>12&&y-x<22||x>25&&y<16&&x+y<46);
                foreach(int x in new[]{1,4,7,25,28,31})Stamp(25,x,2);
                foreach(int y in new[]{8,16,24}){
                    Stamp(25,y==16?4:2,y);Stamp(25,y==16?28:30,y);
                    Stamp(11,7,y+2);Stamp(11,25,y+2);
                }
                Stamp(26,10,6);Stamp(26,24,23);Stamp(28,9,22);
                Stamp(9,10,12,"a");Stamp(9,24,17,"b");
            }
            if(id=="01"){
                Freeze((x,y)=>x>=31&&y<=9&&x-y>=28);
                Decor(10,10,0);Decor(10,29,0);
                foreach(int y in new[]{6,15,24}){Decor(7,0,y);Decor(7,40,y);}
                Stamp(16,1,2);Stamp(12,6,2);Stamp(13,27,2);Stamp(11,37,2);
                Stamp(14,30,2);Stamp(17,34,14);
                foreach(int left in new[]{5,33})for(int y=0;y<2;y++)for(int x=0;x<2;x++)
                    Paint(new(left+x,y),Layer.Shadows,WorkshopArt.ExtraCell(15,x,y),over:true);
                Stamp(0,1,7);Stamp(5,37,7);Stamp(0,1,21);Stamp(0,37,21);
                Belt(4,9,5,WorkshopArt.Train);Belt(28,9,9);
                Belt(4,23,5,WorkshopArt.Parcel,32);Belt(28,23,9,WorkshopArt.Parcel,40);
                Stamp(8,19,14);Stamp(9,12,15,"a");Stamp(9,28,15,"b");
                foreach(int y in new[]{8,22}){Stamp(15,10,y);Stamp(4,12,y+1);}
                Stamp(3,2,27);Stamp(15,32,27);Stamp(4,10,28);Stamp(12,37,27);
                Stamp(12,2,14);Stamp(29,6,14);Stamp(16,37,14);Stamp(13,27,27);
            }
            if(id=="02"){
                Decor(10,20,0);Decor(7,0,8);Decor(7,25,8);
                Decor(10,44,8);Decor(7,34,9);Decor(7,50,9);Decor(7,28,16);
                Freeze((x,y)=>x>33&&y<16&&x+y>51||x<8&&y>25||x>46&&y>25);
                Stamp(1,1,2);Stamp(20,19,2);Stamp(0,1,7);Belt(2,10,6,WorkshopArt.VerticalTrain,40);
                Stamp(19,1,18);Stamp(20,4,22);Stamp(9,6,13,"a");Stamp(8,11,20);Stamp(28,5,7);
                Stamp(18,20,12);Belt(21,7,5,WorkshopArt.VerticalTrain);Stamp(4,22,3);
                Stamp(0,49,12);Belt(37,14,12,WorkshopArt.Parcel,32);Stamp(9,48,23,"b");
                Stamp(29,34,31);Stamp(20,48,31);Stamp(19,49,26);Stamp(18,33,11);
                Stamp(23,2,30);Stamp(18,18,32);Stamp(19,9,33);Stamp(20,23,30);Stamp(8,40,22);
                foreach(var (x,y,k) in new[]{(19,17,976),(20,17,972),(21,17,974),(22,17,970),(23,17,984)}){
                    Paint(new(x,y),Layer.FloorOverlay,k,sheet.AnimationFor(k));
                    map.GetTile(new(x,y),Layer.FloorOverlay)!.CollisionOverride=true;
                }
            }
            if(id=="03"){
                Freeze((x,y)=>Min(x,44-x)+Min(y,36-y)<17||Pow(x-21.5,2)+Pow(y-16.5,2)<30);
                foreach(int k in new[]{0,44}){Decor(7,k,7);Decor(7,k,26);}
                foreach(int k in new[]{1,41}){
                    Stamp(5,k,2);Stamp(23,k,8);Stamp(23,k,24);Stamp(5,k,31);
                }
                Stamp(18,5,2);Belt(8,4,7,WorkshopArt.Train,8);
                Stamp(9,7,10,"a");Stamp(9,37,24,"b");
                Stamp(21,20,15);Stamp(23,30,2);Stamp(11,36,5);Stamp(11,5,6);
                Stamp(11,6,27);Stamp(11,37,27);Stamp(18,10,31);Stamp(18,32,31);
                Stamp(8,20,6);Stamp(8,20,26);
            }
            void Inlay(int x,int y,int length,bool across=false){
                for(int i=0;i<length;i++){
                    var p=new Cell(x+(across?i:0),y+(across?0:i));
                    if(map.IsWalkable(p)&&map.GetTile(p,Layer.FloorOverlay)==null)
                        Paint(p,Layer.FloorOverlay,(id=="03"?894:892)+(across?1:0));
                }
            }
            if(id=="01"){
                foreach(int x in new[]{14,26}){Inlay(x,3,8);Inlay(x,20,10);}
                foreach(int y in new[]{10,20}){Inlay(1,y,13,true);Inlay(27,y,13,true);}
            }
            if(id=="02"){
                Inlay(6,3,16);Inlay(18,3,16);
                Inlay(19,18,18,true);Inlay(7,30,16,true);Inlay(25,30,12,true);
                Inlay(36,31,6);Inlay(48,33,4);
            }
            if(id=="03"){
                foreach(int x in new[]{16,28}){Inlay(x,3,9);Inlay(x,23,12);}
                foreach(int y in new[]{11,23}){Inlay(1,y,15,true);Inlay(29,y,15,true);}
            }
            map.Stories=WorkshopStories(id);
            var errors=DungeonFiles.Check(map,project,world,images);
            Check(errors.Count==0,string.Join("\n",errors));
            var survey=new DungeonConnectivity(map);
            Log(name+" • "+survey.Summary);
            Check(survey.Isolated.Count==0&&survey.Issues.Count==0,string.Join(" ",survey.Issues));
            foreach(string order in new[]{"ab","ba"}){
                var play=new DungeonPlaytest(map,start);
                Check(play.DiscoverStories()?.Trigger=="arrival"&&play.DiscoverStories()==null,"Spoiler or duplicate on arrival");
                bool Walk(Func<Cell,bool> target,bool move=true){
                    var came=new Dictionary<Cell,Cell>{{play.Player,play.Player}};
                    var queue=new Queue<Cell>();queue.Enqueue(play.Player);
                    while(queue.TryDequeue(out var p)){
                        if(target(p)){
                            if(!move)return true;
                            var path=new Stack<Cell>();
                            for(var step=p;step!=play.Player;step=came[step])path.Push(step);
                            while(path.TryPop(out var next)){play.Move(new(next.X-play.Player.X,next.Y-play.Player.Y));play.DiscoverStories();}
                            return play.Player==p;
                        }
                        foreach(var delta in TerrainBrush.Directions.Take(4)){
                            var q=p.Offset(delta);if(play.CanWalk(q)&&came.TryAdd(q,p))queue.Enqueue(q);
                        }
                    }
                    return false;
                }
                bool CanExit(Cell c)=>c==map.Exit;
                Check(!Walk(CanExit,false),"Gate bypass");
                foreach(var page in map.Stories.Where(s=>s.Trigger=="area"))
                    Check(Walk(c=>c.X>=page.X&&c.X<page.X+page.Width&&c.Y>=page.Y&&c.Y<page.Y+page.Height)&&play.Journal.Contains(page),"No walkable clue");
                foreach(char key in order){
                    var obj=map.Objects.Single(o=>o.Id==key.ToString());
                    Check(Walk(c=>c.DistanceTo(obj.Cell)==1)&&play.Interact(obj.Id),"No interaction "+key);
                    play.AdvanceTime(play.TimeMilliseconds+800);play.DiscoverStories();
                    Check(play.Objects["gate"].Open==(key==order[1]),"Incorrect gate state");
                }
                void Clear(int x,int y,int w,int h){
                    foreach(var c in Box(x,y,w,h))Check(play.CanWalk(c),$"{name} aisle blocked at {c}");
                }
                if(id=="02"){
                    Clear(7,0,11,30);Clear(7,19,41,11);Clear(37,19,11,20);Clear(25,17,8,16);
                }else if(id=="03"){
                    Clear(17,0,11,15);Clear(17,19,11,18);
                    Clear(9,5,11,25);Clear(24,5,11,25);
                    Clear(0,12,20,11);Clear(24,12,21,11);
                }else Clear(gate-radius,0,11,height);
                Check(Walk(CanExit)&&play.Exited,"No exit");
                Check(play.Journal.Count==3&&play.DiscoverStories()==null,"Missing story in "+name);
                Log("PASS three unique stories in "+name+" · "+order);
                foreach(var extra in id=="03"?new Cell[]{new(0,17),new(44,17)}:Array.Empty<Cell>())
                    Check(survey.Open.Contains(extra),"Side entrance blocked");
            }
            Log("PASS 11-tile clear main aisles and entrances after opening the gate");
            Log($"PASS both lever orders | {map.Tiles.Count} tiles | {map.Objects.Count} objects | {map.Tiles.Count(t=>t.Layer==Layer.Props&&t.Animation!=null)} animated cargo cells");
            var canvas=new DungeonCanvas{Dungeon=map,Playtest=new DungeonPlaytest(map,start),Artwork=(s,i)=>images.Tile(asset,i)};
            int w=width*64+36,h=height*64+36;
            canvas.Measure(new Size(w,h));canvas.Arrange(new Rect(0,0,w,h));canvas.Fit();canvas.InvalidateVisual();
            string preview="Previews/"+id+"-"+name.Replace(" ","-")+".png";
            Shot(canvas,w,h,Out(preview));
            if(id is "01" or "02")views.Add(canvas);
            string archive=Out("Exports/"+map.Id+".zip");
            DungeonFiles.Export(archive,map,project,world,world,images);
            using var zip=ZipFile.OpenRead(archive);
            Check(zip.GetEntry("authoring.json")!=null&&zip.GetEntry("dungeon.json")!=null,"Missing export");
            using(var reader=zip.GetEntry("dungeon.json")!.Open()){
                using var export=JsonDocument.Parse(reader);
                var body=export.RootElement.GetProperty("dungeon");
                Check(body.GetProperty("stories").GetArrayLength()==3,"Missing story export");
                if(map.Zone!=null)Check(body.GetProperty("explorationEnabled").GetBoolean(),"Shared map formation is required");
            }
            using var stream=zip.GetEntry("assets/"+asset.File)!.Open();
            Check(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)).Equals(asset.Sha256,StringComparison.OrdinalIgnoreCase),"Export art mismatch");
            Log("PASS native editor export and atlas readback");
        }
        WorkshopArt.BeltProof(Out("Previews"),views);
        Log("PASS full-opacity travel across every seam and loop, with both ends masked by machines on all seven loaded lines");
        foreach(var (idx,label,x,y,w,h) in new[]{
            (0,"Assembly • eastbound toy belt",4,8,5,2),(0,"Packing • eastbound gift belt",4,22,5,2),
            (1,"Assembly • southbound toy belt",2,10,1,6),(0,"Stamping press with toy line",1,7,8,3),
            (0,"Frozen press with belt",28,7,12,3),(0,"Brass floor inlay",19,14,3,3),
            (0,"Gift wrapping station",27,2,5,3),(1,"Piston and belt states",19,17,5,1),
            (2,"Heart engine",20,15,4,4),(1,"Damaged press",20,12,3,3)}){
            var piece=DungeonPrefabs.Capture(project.Dungeons[idx],new(new(x,y),new(x+w-1,y+h-1)),label,out var error);
            Check(piece!=null,error);piece!.Name="Workshop / "+piece.Name;
            project.Prefabs.Add(piece);
        }
        foreach(var source in project.Dungeons){
            var entrance=new DungeonDefinition{Width=11,Height=5,Id=Guid.NewGuid().ToString("N"),Name="Workshop / Wide gate / "+source.Name};
            var gate=source.Objects.Single(o=>o.Id=="gate");
            foreach(var c in Box(0,0,11,5)){
                int index=source.GetTile(gate.Cell.Offset(c),Layer.Floor)!.Index;
                entrance.Paint(c,Layer.Floor,new(){AssetId=asset.Id,Cell=c,Layer=Layer.Floor,Index=index});
            }
            foreach(var (key,pos) in new[]{("gate",new Cell(0,0)),("a",new Cell(0,4)),("b",new Cell(10,4))})
                entrance.Objects.Add(source.Objects.Single(o=>o.Id==key).CopyPlacement(key,pos,null,""));
            entrance.Rules.AddRange(source.Rules);
            project.Prefabs.Add(entrance);
        }
        var manifest=new DungeonMapPack(sheet with{Path="Workshop/"+file},styles,project.Prefabs.ToArray());
        File.WriteAllText(Out("Catalogue/Workshop.map-pack.json"),JsonSerializer.Serialize(manifest,json));
        var season=new SeasonDefinition{Id="frostlight",Title="Frostlight workshop preview",Enabled=true,StaffOnly=true,
            MapPlan=new(project.Dungeons.Select(m=>new IRLMMO.Activities.SeasonMap(m.Id)).ToArray(),project.Dungeons.Single(m=>m.Zone!=null).Id)};
        FestivalMapUpload.ValidatePlan(season,project);
        Check(FestivalMapUpload.HasMaps(project,season)&&project.Dungeons.All(m=>!season.Plan.Allows(m.Id,false,false,true)
            &&!season.Plan.Allows(m.Id,true,true,false)&&season.Plan.Allows(m.Id,true,true,true)),"Seasonal membership policy");
        season.Export(Out("Builder/obj/StaffSeason.zip"));
        Log("PASS offline event export with restricted maps, shared entry, closed season and staff-only access");
        var workspace=new WorkspaceState();
        foreach(var m in project.Dungeons)workspace.Maps[m.Id]=MapBaseline.Create(m,"Unverified","");
        var offline=new DungeonProject{Dungeons=project.Dungeons,Assets=project.Assets,Workspace=workspace};
        var sample=Out("Builder/obj/WorkshopSample.json");
        ContentFiles.SaveDraft(sample,world,ContentFiles.Copy(world),dungeons:offline);
        var readback=ContentFiles.OpenDraft(sample).Dungeons!;
        Check(readback.Dungeons.Count==4 && readback.Prefabs.Count==0 && !readback.Workspace!.Changes(readback).Any(),"Sample failed to reload");
        Check(manifest.Prefabs[0].Tiles.Count(t=>t.Animation!=null)==10,"Prefab lost its animation");
        Check(manifest.Prefabs.Take(4).All(p=>p.Objects.Count(o=>o.IsAnimated&&o.Kind==Kind.Prop)==2),"Prefab lost its machines");
        Log("PASS clean offline workspace readback • 4 maps and 14 built-in prefabs");
        File.WriteAllText(Out("Workshop.project.json"),JsonSerializer.Serialize(project,json));
        File.WriteAllLines(Out("Verification.txt"),log);
    }

    static void CheckToyRoomPicker(){
        var folder=AppContext.BaseDirectory;
        Check(File.Exists(Path.Combine(folder,"workshop-fixture-only")),"Run in the disposable fixture directory");
        var store=new EditorStorage(folder);
        var maps=ContentFiles.OpenDraft(store.WorkspacePath).Dungeons!.Dungeons;
        Check(maps.Count==4&&maps.All(m=>m.Id.StartsWith("toy_prototype_")),"Unexpected workspace");
        var app=new App{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        JournalPreview(folder);
        var window=new MainWindow();
        const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        typeof(MainWindow).GetMethod("NavigateTo",flags)!.Invoke(window,[6,null,null]);
        var tool=((Delegate)typeof(MainWindow).GetField("openDungeonRecord",flags)!.GetValue(window)!).Target!;
        object Field(string key)=>tool.GetType().GetField(key,flags)!.GetValue(tool)!;
        var picker=(System.Windows.Controls.ComboBox)Field("maps");
        var canvas=(DungeonCanvas)Field("canvas");
        Check(picker.Items.Count==4,"Not all maps loaded");
        var packs=(System.Windows.Controls.ComboBox)Field("packs");
        Check(packs.Items.Contains("Workshop"),"Missing workshop palette");
        packs.SelectedItem="Workshop";
        var builtIns=(System.Windows.Controls.ComboBox)Field("prefabList");
        Check(builtIns.Items.Count==14,"Missing shipped prefabs");
        var art=FestivalMapUpload.Images(folder);
        var shipped=new DungeonArtLibrary(folder);
        var sheet=shipped.Sheets.Single(s=>s.Pack=="Workshop");
        var project=ContentFiles.OpenDraft(store.WorkspacePath).Dungeons!;
        var world=ContentFiles.OpenSnapshot(Path.Combine(folder,"starter-content.json"));
        foreach(var preset in shipped.Presets.Keys){
            var target=new DungeonDefinition{Width=20,Height=20};
            var copy=DungeonAreaContent.Capture(preset,DungeonPrefabs.Bounds(preset),out var error);
            Check(copy!=null,error);
            copy!.Paste(target,new(1,1),()=>Guid.NewGuid().ToString("N"));
            Check(target.Objects.All(o=>o.CanPlaceAt(target,o.Cell))&&target.Tiles.Count==preset.Tiles.Count,"Stamp "+preset.Name);
            if(preset.Rules.Count>0){
                var ids=target.Objects.Select(o=>o.Id).ToHashSet();
                Check(target.Rules.Count==2&&target.Rules.All(r=>ids.Contains(r.SourceId)&&ids.Contains(r.TargetId)
                      &&ids.Contains(r.RequiredSwitchId!)),"Gate lost switch bindings");
            }
        }
        Check(art.Tile(sheet.Asset,0)!=null,"Missing package art");
        foreach(var m in maps)DungeonFiles.Export(Path.Combine(folder,m.Id+".zip"),m,project,world,world,art);
        var mirror=Path.Combine(folder,"Docs","Frostlight","Workshop");
        Directory.CreateDirectory(mirror);
        foreach(var m in maps)File.Copy(Path.Combine(folder,m.Id+".zip"),Path.Combine(mirror,m.Id+".zip"),true);
        var previewSeason=new SeasonDefinition{Id="frostlight",Title="Workshop",Enabled=true,StaffOnly=true,
            MapPlan=new(maps.Select(m=>new IRLMMO.Activities.SeasonMap(m.Id)).ToArray(),maps.Single(m=>m.Zone!=null).Id)};
        using var transport=new FestivalTransport(folder,version:"Workshop");
        var pending=new DungeonProject{Dungeons=maps,Assets=project.Assets};
        FestivalMapUpload.Publish(new Uri("https://portal.invalid/"),new string('A',64),previewSeason,pending,world,world,
            art,Console.WriteLine,transport).GetAwaiter().GetResult();
        Check(transport.Calls.SequenceEqual(previewSeason.Plan.Ids.Append(previewSeason.Id)),"Unexpected mock publish order");
        Console.WriteLine("PASS shipped catalogues, 14 built-in stamps and four exports via seasonal artwork lookup");
        for(int i=0;i<maps.Count;i++){
            picker.SelectedIndex=i;
            var preview=tool.GetType().GetMethod("Preview",flags)!;
            preview.Invoke(tool,null);
            Check(canvas.Playtest!=null && canvas.Artwork!(canvas.Dungeon!.Tiles.First().AssetId!,0)!=null,"No art or playtest");
            Check(canvas.Playtest!.Journal.Count==1,"Expected just the opening page");
            Console.WriteLine("PASS editor picker and playtest • "+canvas.Dungeon!.Name);
            preview.Invoke(tool,null);
        }
        // A new dungeon has no atlas in its project. Merely selecting a built-in
        // must not change it, and the first stamp must bring along the artwork.
        var blank=new DungeonDefinition{Id="blank_workshop_check",Name="Empty workshop",Width=32,Height=20};
        var local=(DungeonProject)tool.GetType().GetProperty("Project",flags)!.GetValue(tool)!;
        local.Dungeons.Clear();local.Dungeons.Add(blank);local.Assets.Clear();
        tool.GetType().GetMethod("SelectMap",flags)!.Invoke(tool,[blank]);
        builtIns.SelectedIndex=0;
        tool.GetType().GetMethod("StampPrefab",flags)!.Invoke(tool,null);
        Check(local.Assets.Count==0,"Selecting a preset edited an empty map");
        tool.GetType().GetMethod("PlaceSelectedArea",flags)!.Invoke(tool,[new Cell(2,3),false]);
        Check(local.Assets.Any(a=>a.Id==sheet.Asset.Id)&&blank.Tiles.Count(t=>t.Animation!=null)==10 &&
            blank.Objects.Count(o=>o.IsAnimated)==2,"First stamp did not carry artwork and both animated machines");
        Console.WriteLine("PASS first stamp in empty editor project");
        app.Shutdown();
    }
}
