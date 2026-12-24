using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace WSHelper
{
    internal sealed class Monitor : IDisposable
    {
        private readonly Playfield field = new Playfield();
        private readonly Damage damage = new Damage();
        private readonly ImpactVision impacts = new ImpactVision();
        private readonly HitTracker tracker = new HitTracker();
        private long nextFrame;
        public readonly Countdown Timer = new Countdown();
        public readonly Game Game;
        public bool Failed { get; private set; }
        public string LastEvent { get; private set; }
        public Monitor(Game game)
        {
            Game = game;
        }

        public void Step(long now)
        {
            Timer.Active = Game.Foreground;
            if (!Timer.Active)
            {
                tracker.Leave(now);
                Failed = false;
                nextFrame = 0;
                return;
            }
            if (now < nextFrame) return;
            nextFrame = now + 58;
            bool ready;
            try { ready = field.Capture(Game); }
            catch (Win32Exception) { ready = false; }
            catch (ExternalException) { ready = false; }
            if (!ready)
            {
                Timer.Active = false;
                Failed = Game.Foreground;
                if(!Failed) tracker.Leave(now);
                nextFrame = now + 200;
                return;
            }
            Failed = false;
            damage.Scan(field.Pixels,68);
            int maximum;
            int mana=ManaReader.Read(field.Pixels,out maximum);
            impacts.Scan(field.Pixels,68);
            if(!Game.Foreground)
            {
                Timer.Active=false;
                tracker.Leave(now);
                return;
            }
            if (tracker.Frame(Timer,now,damage.Bars,mana,maximum,impacts.Lines))
                LastEvent = DateTime.Now.ToString("HH:mm:ss")+"  "+tracker.Source;
        }

        public void Dispose()
        {
            field.Dispose();
        }
    }
}
