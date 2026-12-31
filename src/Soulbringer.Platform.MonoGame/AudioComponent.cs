// SPDX-License-Identifier: GPL-3.0-or-later
using Microsoft.Xna.Framework;
using Soulbringer.Audio;
using Soulbringer.Play;

namespace Soulbringer.Platform.MonoGame
{
    // Drives LevelAudio from a PlaySession once per frame (added to the host Game's Components, so the viewer
    // needs no audio code). The hero's footstep events come from HeroAnimator.Footsteps / LastFootX/Y.
    public class AudioComponent : GameComponent
    {
        public LevelAudio Audio;
        public PlaySession Play;

        public AudioComponent(Game game, LevelAudio audio, PlaySession play) : base(game)
        {
            Audio = audio;
            Play = play;
        }

        public override void Update(GameTime gameTime)
        {
            float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
            Audio.SamplesOff = Play.SamplesOff;
            Audio.Attached = Play.AttachedSounds;
            Audio.Update(dt, Play.Camera.Eye, Play.Camera.Target, Play.HeroAnim.Footsteps,
                Play.HeroAnim.LastFootX, Play.HeroAnim.LastFootY);
            Soulbringer.Atmosphere.Weather weather = Play.Script != null ? Play.Script.Weather : null;
            if (weather != null)
                Audio.UpdateWeather(weather.Enable, weather.AmbienceRaining(), weather.AmbienceVolume());
            foreach (Soulbringer.Play.SoundRequest r in Play.Sounds)
            {
                if (r.Stop)
                    Audio.StopNamed(r.Name);
                else if (r.Loop)
                {
                    float x = r.X, y = r.Y;
                    if (r.Area != null && !Audio.AreaPoint(r.Area, out x, out y))
                        continue;
                    Audio.PlayLoopNamed(r.Name, x, y, r.Volume > 0 ? r.Volume : 1.0f);
                }
                else if (r.MovingLoop)
                    Audio.MoveLoop(r.Name, r.X, r.Y);
                else if (r.Name != null)
                    Audio.PlayNamed(r.Name, r.X, r.Y);
                else
                    Audio.PlayIndexed(r.Index, r.X, r.Y, r.TrackPosition);
            }
            Play.Sounds.Clear();
            Play.Combat.EndCries(Audio.IsNamedPlaying);
        }
    }
}
