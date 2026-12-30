// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // UUComplete person [t]: until the character's task ends or game time End. was: wait_for_person_complete
    public class ActorWait : ScriptWait
    {
        public ScriptActor Actor;
        public double End;

        public override bool Done(ScriptEngine engine)
        {
            return !Actor.Busy() || engine.GameTime >= End;
        }

        // The walk arrives, the clip ends, the turn is made (and so on through a controller sequence).
        public override void FastForward(ScriptEngine engine)
        {
            ScriptWorld w = engine.Host as ScriptWorld;
            if (w != null)
                w.FinishActor(Actor);
        }

        public override string Describe() { return "UUComplete " + Actor.Name + " (" + (Actor.Control != null ? Actor.Control.Describe() : Actor.Task.ToString()) + ")"; }
    }
}
