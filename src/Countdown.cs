using System;
using System.Collections.Generic;
using System.Drawing;

namespace WSHelper
{
    internal sealed class Countdown
    {
        public const int Duration = 30000;
        public long LastHit { get; private set; }
        public int Hits { get; private set; }
        public bool Active { get; set; }

        public Countdown() { LastHit = -1; }

        public bool Hit(long now)
        {
            if (!Active) return false;
            LastHit = now;
            Hits++;
            return true;
        }

        public long Left(long now)
        {
            return LastHit < 0 ? 0 : Math.Max(0, Duration - Math.Max(0,now - LastHit));
        }
    }

    internal sealed class HitTracker
    {
        private sealed class Track
        {
            public Point Position;
            public int Bar, Visited;
            public long MissingSince = -1;
            public bool Confirmed = true;
        }
        private readonly List<Track> tracks = new List<Track>();
        // Retain each missing bar separately. A new bar can still trigger immediately.
        private const int OcclusionMs = 2000;
        private const int MotionGraceMs = 300;
        private const int MotionRange = 80;
        private const int ReacquireRange = 40;
        private long awaySince=-1;
        private readonly ImpactEvidence evidence=new ImpactEvidence();
        private readonly List<PendingBar> pending=new List<PendingBar>();
        public string Source {get;private set;}

        private sealed class PendingBar
        {
            public Point Center;
            public long Time;
        }

        public void Leave(long now)
        {
            if(awaySince>=0) return;
            awaySince=now;
            evidence.Reset();
        }

        // Damage text can appear above or below a head, then float upwards.
        private static bool Nearby(Point a,Point b)
        {
            return Math.Abs(a.X-b.X)<=MotionRange && Math.Abs(a.Y-b.Y)<=145;
        }

        // If two nearby bars move together, the nearest old position can belong
        // to the next bar. Allow moving an earlier match to another valid track.
        private bool Match(IList<Point> bars, int index, int visit, long now)
        {
            Point bar=bars[index];
            while(true)
            {
                Track best=null;
                int distance=int.MaxValue;
                foreach (var track in tracks)
                {
                    if (track.Visited==visit) continue;
                    int dx=Math.Abs(bar.X-track.Position.X), dy=Math.Abs(bar.Y-track.Position.Y);
                    // Allow a large movement between frames, but avoid claiming a
                    // nearby monster from a stale position after a longer gap.
                    int range=track.MissingSince>=0 && now-track.MissingSince>=MotionGraceMs
                        ? ReacquireRange : MotionRange;
                    if (dx>range || dy>range) continue;
                    int score=dx+dy+(track.MissingSince>=0 ? 12 : 0)+(track.Bar>=0 ? 180 : 0);
                    if (score>=distance) continue;
                    best=track;
                    distance=score;
                }
                if (best==null) return false;
                best.Visited=visit;
                if (best.Bar<0 || Match(bars,best.Bar,visit,now))
                {
                    best.Bar=index;
                    return true;
                }
            }
        }

        public bool Frame(Countdown timer, long now, IList<Point> bars,
                          int mana=-1,int maximum=0,IList<Point> numbers=null)
        {
            if (!timer.Active) {Leave(now);return false;}
            if(awaySince>=0 && now-awaySince>OcclusionMs)
            {
                // Only the first valid frame after a long focus loss can reset
                // stale tracks. A failed capture is not an empty playfield.
                if(bars.Count==0) tracks.Clear();
                else foreach(var track in tracks) track.Confirmed=false;
            }
            awaySince=-1;
            tracks.RemoveAll(t=>t.MissingSince>=0 && now-t.MissingSince>=OcclusionMs);
            pending.RemoveAll(p=>now-p.Time>=OcclusionMs);
            foreach (var track in tracks) {track.Bar=-1;track.Visited=0;}
            int oldCount=tracks.Count;
            for(int i=0;i<bars.Count;i++)
                if(!Match(bars,i,i+1,now)) tracks.Add(new Track {Bar=i,Position=bars[i]});
            foreach (var track in tracks)
            {
                if(track.Bar>=0)
                {
                    track.Position=bars[track.Bar];
                    track.MissingSince=-1;
                }
                else if(track.MissingSince<0) track.MissingSince=now;
            }
            bool fresh=false;
            for(int i=oldCount;i<tracks.Count;i++)
            {
                // A bar exposed after a fallback confirmation consumes only
                // that one pending impact. Other new bars still count.
                int match=pending.FindIndex(p=>Nearby(p.Center,tracks[i].Position));
                if(match>=0) pending.RemoveAt(match);
                else fresh=true;
            }
            Point? hit=evidence.Observe(now,mana,maximum,numbers,tracks.Count>oldCount);
            if(fresh) Source="新血条";
            else
            {
                if(!hit.HasValue || pending.Exists(p=>Nearby(p.Center,hit.Value))) return false;
                Track nearest=null;
                int best=int.MaxValue;
                foreach(var track in tracks)
                {
                    if(!Nearby(track.Position,hit.Value)) continue;
                    int distance=Math.Abs(track.Position.X-hit.Value.X)+Math.Abs(track.Position.Y-hit.Value.Y);
                    if(distance<best) {best=distance;nearest=track;}
                }
                if(nearest!=null)
                {
                    if(nearest.Confirmed) return false;
                    nearest.Confirmed=true;
                }
                else pending.Add(new PendingBar {Center=hit.Value,Time=now});
                Source="扣蓝 + 伤害";
            }
            return timer.Hit(now);
        }
    }
}
