// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // A leaf: MoveC_1tel as a controller (AddControl person MoveC_1tel record point): the walk to the record, then
    // the point behind it (a teleport record of this level, or a `t_` level exit the person leaves the level by).
    // Completes on arrival: at the point, or at the exit (ScriptWorld's MoveC_1tel walkers' check then sends the
    // person to the other level). was: the ai.dll go-to built by ai_assign_named_scene_record_to_person (0x5ca430,
    // vfn 0xfc) on the empty slot of script_execute_sub_command (0x5cb610), appended by AddControl (0x5c4130, +0x1d4)
    public class TeleMoveControl : ScriptControl
    {
        public string Exit;           // the record walked to (FS_ELRIC_1)
        public string Point;          // where the person comes out (pALLIS_IN_HALL, in faith1)
        public bool Run;              // the optional last word
        bool started;

        public override void Restart() { started = false; }

        public override bool Tick(ScriptWorld w, ScriptActor a, float dt)
        {
            if (started && a.TaskOwner == this)
            {
                if (a.Task == ScriptTask.Move)
                    return false;
                if (a.Fighter != null && a.LeaveTo == null)
                {
                    a.Fighter.HomeX = a.Mover.X;   // the post follows the walk, as MoveControl's
                    a.Fighter.HomeY = a.Mover.Y;
                    a.Fighter.HomeHeading = a.Mover.Heading;
                }
                return true;
            }
            started = true;
            if (!w.StartTeleWalk(a, Exit, Point, Run, false))
                return true;   // an unknown record or point: nothing to do
            a.TaskOwner = this;
            return false;
        }

        public override string Describe() { return "MoveC_1tel(" + Exit + ", " + Point + ")"; }
    }
}
