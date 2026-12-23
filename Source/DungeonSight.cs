using Cell = IRLMMO.GameEditor.DungeonCell;
namespace IRLMMO.GameEditor;

// Integer grid traversal from cell centre to cell centre. The first obstacle is
// visible, but neither a diagonal crack nor the cell behind an obstacle is.
internal static class DungeonSight
{
    internal static bool Clear(Cell from, Cell to, Func<Cell,bool> opaque)
    {
        int x=from.X, y=from.Y;
        int dx=Math.Abs(to.X-x), dy=Math.Abs(to.Y-y);
        int sx=Math.Sign(to.X-x), sy=Math.Sign(to.Y-y);
        int nextX=dy, nextY=dx;
        while(x!=to.X || y!=to.Y)
        {
            if(nextX==nextY && (opaque(new(x+sx,y)) || opaque(new(x,y+sy)))) return false;
            bool horizontal=nextX<=nextY, vertical=nextY<=nextX;
            if(horizontal) { x+=sx; nextX+=2*dy; }
            if(vertical) { y+=sy; nextY+=2*dx; }
            if((x!=to.X || y!=to.Y) && opaque(new(x,y))) return false;
        }
        return true;
    }

    // Fill connected terrain inside the circle. Obstacles have no shadow.
    // Stop on the visible side of a wall or gate, even at diagonal contacts.
    internal static void Circle(Cell centre, int radius, int width, int height, Func<Cell,bool> opaque,
        Func<Cell,bool> inside, Func<Cell,bool> openGate, Action<Cell> reveal)
    {
        int side=radius*2+1;
        var visited=new bool[side*side];
        var queue=new Queue<Cell>();
        void Visit(Cell from,Cell at)
        {
            int dx=at.X-centre.X, dy=at.Y-centre.Y;
            if(at.X<0 || at.Y<0 || at.X>=width || at.Y>=height || dx*dx+dy*dy>radius*radius)return;
            int index=(dy+radius)*side+dx+radius;
            if(visited[index])return;
            bool edge=opaque(at);
            if(!edge && inside(from) && !inside(at) && !openGate(from) && !openGate(at))return;
            visited[index]=true;
            reveal(at);
            if(!edge)queue.Enqueue(at);
        }
        Visit(centre,centre);
        while(queue.TryDequeue(out var c))
        {
            Visit(c,new(c.X-1,c.Y)); Visit(c,new(c.X+1,c.Y));
            Visit(c,new(c.X,c.Y-1)); Visit(c,new(c.X,c.Y+1));
        }
    }

    // A face and its cap use adjacent tiles. Never propagate visibility from
    // the decorative second tile or grant access to its occupants.
    internal static void WallArt(Cell cell, bool boundary, Func<Cell,bool> wall, Action<Cell> add)
    {
        if(!boundary){
            // The outer tile at a two-wall join is diagonal to the inside corner.
            for(int dx=-1;dx<=1;dx+=2) {
                if(!wall(new(cell.X+dx,cell.Y)))continue;
                for(int dy=-1;dy<=1;dy+=2) {
                    var corner=new Cell(cell.X+dx,cell.Y+dy);
                    if(wall(new(cell.X,cell.Y+dy)) && wall(corner))WallArt(corner,true,wall,add);
                }
            }
            return;
        }
        for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
            var tile=new Cell(cell.X+dx,cell.Y+dy);
            if(wall(tile))add(tile);
        }
    }

    // A named room can include a dividing wall. Ignore distance inside it, but
    // stop at the first wall or closed doorway on each connected floor path.
    internal static void Room(Cell start, Cell min, Cell max, Func<Cell,bool> opaque, Action<Cell> reveal)
    {
        int width=max.X-min.X+1;
        var visited=new bool[width*(max.Y-min.Y+1)];
        var queue=new Queue<Cell>();
        void Visit(Cell cell)
        {
            if(cell.X<min.X || cell.Y<min.Y || cell.X>max.X || cell.Y>max.Y) return;
            int index=(cell.Y-min.Y)*width+cell.X-min.X;
            if(visited[index]) return;
            visited[index]=true;
            reveal(cell);
            if(!opaque(cell)) queue.Enqueue(cell);
        }
        Visit(start);
        while(queue.TryDequeue(out var cell))
        {
            Visit(new(cell.X-1,cell.Y)); Visit(new(cell.X+1,cell.Y));
            Visit(new(cell.X,cell.Y-1)); Visit(new(cell.X,cell.Y+1));
        }
    }
}
