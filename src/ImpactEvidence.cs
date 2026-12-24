using System;
using System.Collections.Generic;
using System.Drawing;

namespace WSHelper
{
    // A cast may spend MP before the impact is drawn. A multi-line spell still
    // contributes only one confirmation. Never join evidence across clients.
    internal sealed class ImpactEvidence
    {
        private sealed class Line
        {
            public Point Center;
            public long Seen;
        }
        private readonly List<Line> lines=new List<Line>();
        private long spentAt=-1, appearedAt=-1, lastRead=-1;
        private int previous=-1, previousMax;
        private Point impact;

        public void Reset()
        {
            previous=-1;
            spentAt=appearedAt=lastRead=-1;
            lines.Clear();
        }

        private bool NewLine(Point center,long now)
        {
            Line match=null;
            int best=int.MaxValue;
            foreach(var line in lines)
            {
                int dx=Math.Abs(line.Center.X-center.X);
                int dy=center.Y-line.Center.Y;
                int score=dx+2*Math.Abs(dy);
                if(line.Seen==now || dx>64 || dy>12 || dy< -45 || score>=best) continue;
                best=score;
                match=line;
            }
            bool fresh=match==null;
            if(fresh) {match=new Line();lines.Add(match);}
            match.Center=center;
            match.Seen=now;
            return fresh;
        }

        public Point? Observe(long now,int mana,int maximum,IList<Point> numbers,bool barConfirmed)
        {
            if(lastRead>=0 && now-lastRead>450) Reset();
            bool baseline=lastRead<0;
            lastRead=now;
            if(maximum>0 && previousMax>0 && previousMax!=maximum)
            {
                spentAt=appearedAt=-1;
                previous=-1;
            }
            if(mana<0 || maximum<=0 || mana>maximum) mana=-1;
            if(previous>mana && mana>=0) spentAt=now;
            previous=mana;
            previousMax=maximum;
            if(now-spentAt>1100) spentAt=-1;
            if(now-appearedAt>180) appearedAt=-1;

            lines.RemoveAll(l=>now-l.Seen>320);
            if(numbers!=null)
                foreach(var point in numbers)
                    if(NewLine(point,now) && !baseline)
                    {
                        appearedAt=now;
                        impact=point;
                    }
            if(!barConfirmed && (spentAt<0 || appearedAt<0)) return null;
            spentAt=appearedAt=-1;
            return barConfirmed ? (Point?)null : impact;
        }
    }
}
