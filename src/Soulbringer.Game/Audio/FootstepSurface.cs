// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Audio
{
    // Footstep surface of a place (tnames.dat column 4). Names from the `sfxinfo` console command.
    // was: cmd_sfxinfo in console_exec_game_command_ext (0x4c8ab0)
    public enum FootstepSurface
    {
        Generic = 0,
        Gravel = 1,
        LightSandStone = 2,
        DeepSand = 3,
        StoneTiled = 4,
        WetGround = 5,
        WoodenFloor = 6,
        IcyGround = 7,
        Carpet = 8,
    }
}
