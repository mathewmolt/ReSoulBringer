// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.DevTools;
using Soulbringer.Render;
using Soulbringer.Ui;
using Xunit;

namespace Soulbringer.Tests
{
    // NF-030 retro look: target size, dither maths, the options row, the console command and options.ini.
    public class RetroLookTests
    {
        [Theory]
        [InlineData(1920, 1080, 480, 853, 480)]   // 16:9 Hor+: wider than 640
        [InlineData(1280, 960, 480, 640, 480)]    // 4:3 -> the original's 640x480
        [InlineData(2560, 1080, 600, 1422, 600)]
        [InlineData(800, 400, 480, 800, 400)]     // already below the height: unchanged
        public void TargetKeepsTheAspectAtTheHeight(int w, int h, int height, int ew, int eh)
        {
            int tw, th;
            RetroLook.TargetSize(w, h, height, out tw, out th);
            Assert.Equal(ew, tw);
            Assert.Equal(eh, th);
        }

        [Fact]
        public void DitherOffsetsAreCentredWithinHalfAStep()
        {
            float sum = 0;
            for (int y = 0; y < 4; y++)
            {
                for (int x = 0; x < 4; x++)
                {
                    float d = RetroLook.DitherOffset(x, y, 31) * 31;
                    Assert.InRange(d, -0.5f, 0.5f);
                    sum += d;
                }
            }
            Assert.Equal(0, sum, 4);
            Assert.Equal(RetroLook.DitherOffset(1, 2, 63), RetroLook.DitherOffset(5, 6, 63));   // 4x4 tile repeats
        }

        [Fact]
        public void DitherKeepsTheMeanOfAnInBetweenShade()
        {
            // A flat 0.3 sits between 5-bit steps 9/31 and 10/31: undithered it bands to one step, dithered the
            // 4x4 tile averages back to about 0.3.
            float flat = RetroLook.Quantise(0.3f, 0, 0, 31, false);
            Assert.Equal(9.0f / 31, flat, 5);
            float mean = 0;
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++)
                    mean += RetroLook.Quantise(0.3f, x, y, 31, true) / 16;
            Assert.InRange(mean, 0.3f - 1.0f / 31 / 16, 0.3f + 1.0f / 31 / 16);
            // black and white stay exact
            for (int i = 0; i < 16; i++)
            {
                Assert.Equal(0.0f, RetroLook.Quantise(0.0f, i & 3, i >> 2, 31, true));
                Assert.Equal(1.0f, RetroLook.Quantise(1.0f, i & 3, i >> 2, 31, true));
            }
        }

        [Fact]
        public void OffByDefault()
        {
            GameSettings s = new GameSettings();
            Assert.False(s.RetroLook);
            Assert.Equal(0, s.RetroMode);
            Assert.Equal(480, s.RetroHeight);
        }

        [Fact]
        public void OptionsRowCyclesOffPixelsSixteenBit()
        {
            UiFlow flow = new UiFlow();
            flow.OpenGameMenu();
            OptionsMenu o = (OptionsMenu)flow.Menu;
            MenuItem retro = o.Find("retro");
            Assert.NotNull(retro);
            Assert.Equal(0, retro.Value);
            Assert.Equal(UiAction.SettingsChanged, flow.Update(Click(retro.Rect)));
            Assert.True(flow.Settings.RetroLook);
            Assert.False(flow.Settings.Retro16Bit);
            flow.Update(Click(retro.Rect));
            Assert.True(flow.Settings.RetroLook);
            Assert.True(flow.Settings.Retro16Bit);
            flow.Update(Click(retro.Rect));
            Assert.False(flow.Settings.RetroLook);
            // the display settings share one line between Always Run and the sliders, left to right without overlap
            float top = o.Find("alwaysrun").Rect.Y1, bottom = o.Find("music").Rect.Y0, prevX = 0;
            foreach (string id in new[] { "hud", "fullscreen", "retro" })
            {
                MenuItem m = o.Find(id);
                Assert.True(m.Rect.Y0 >= top && m.Rect.Y1 <= bottom, id);
                Assert.Equal(o.Find("hud").Rect.Y0, m.Rect.Y0);
                Assert.True(m.Rect.X0 >= prevX && m.ValueRect.X0 >= m.Rect.X1, id);
                prevX = m.ValueRect.X1;
            }
        }

        [Fact]
        public void ConsoleCommandSetsAndSaves()
        {
            DevConsole c = new DevConsole();
            GameCommands g = GameCommands.Register(c, null, null, new DevOptions());
            GameSettings s = new GameSettings();
            int saved = 0;
            g.Settings = s;
            g.SettingsChanged = () => saved++;
            c.Submit("retro");
            Assert.True(s.RetroLook);
            c.Submit("retro pixels");
            Assert.False(s.Retro16Bit);
            c.Submit("retro 600");
            Assert.Equal(600, s.RetroHeight);
            Assert.True(s.RetroLook);
            c.Submit("retro off");
            Assert.False(s.RetroLook);
            Assert.Equal(4, saved);
        }

        [Fact]
        public void OptionsFileRoundTripsAndKeepsOtherKeys()
        {
            string dir = Path.Combine(Path.GetTempPath(), "sb-retro-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(dir, "options.ini");
            try
            {
                GameSettings fresh = new GameSettings();
                GameSettingsStore.Load(fresh, path);   // missing file: defaults
                Assert.False(fresh.RetroLook);
                Directory.CreateDirectory(dir);
                File.WriteAllText(path, "future_key=7\n");
                GameSettings s = new GameSettings { RetroLook = true, RetroHeight = 600, Retro16Bit = false };
                Assert.True(GameSettingsStore.Save(s, path));
                GameSettings back = new GameSettings();
                GameSettingsStore.Load(back, path);
                Assert.True(back.RetroLook);
                Assert.Equal(600, back.RetroHeight);
                Assert.False(back.Retro16Bit);
                Assert.Contains("future_key=7", File.ReadAllText(path));
            }
            finally
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
        }

        static UiInput Click(UiRect r)
        {
            UiInput i = new UiInput();
            i.PointerX = (r.X0 + r.X1) / 2;
            i.PointerY = (r.Y0 + r.Y1) / 2;
            i.PointerMoved = true;
            i.Click = true;
            i.PointerDown = true;
            return i;
        }
    }
}
