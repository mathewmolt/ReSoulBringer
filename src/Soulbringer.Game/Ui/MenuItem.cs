// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Ui
{
    // One focusable element of a menu screen. Rects are in the 640x480 virtual space.
    public class MenuItem
    {
        public string Id;
        public MenuItemKind Kind;
        public UiRect Rect;          // hit area (and where a button label is centred)
        public UiRect ValueRect;     // choice/slider: where the value is shown; slider: the bar
        public string Label;         // text key or literal
        public string[] Choices;     // text keys of a Choice's values
        public int Value;
        public int Min, Max = 100, Step = 10;
        public bool Enabled = true;
        public bool ArtOnly;         // label-free control already painted into the background
        public bool PointerOnly;     // skipped by Up/Down (the title's music toggle keeps the five entries' wrap)
        public bool Dimmed;          // drawn like a disabled item but still focusable (clicking explains why, NF-034)

        public static MenuItem Button(string id, string label, UiRect rect)
        {
            MenuItem m = new MenuItem();
            m.Id = id;
            m.Kind = MenuItemKind.Button;
            m.Label = label;
            m.Rect = rect;
            return m;
        }

        public static MenuItem Choice(string id, string label, UiRect rect, UiRect valueRect, string[] choices, int value)
        {
            MenuItem m = Button(id, label, rect);
            m.Kind = MenuItemKind.Choice;
            m.ValueRect = valueRect;
            m.Choices = choices;
            m.Value = value;
            return m;
        }

        public static MenuItem Slider(string id, string label, UiRect rect, UiRect bar, int value)
        {
            MenuItem m = Button(id, label, rect);
            m.Kind = MenuItemKind.Slider;
            m.ValueRect = bar;
            m.Value = value;
            return m;
        }

        public bool Focusable()
        {
            return Enabled && Kind != MenuItemKind.Label;
        }

        public void Cycle(int dir)
        {
            if (Kind == MenuItemKind.Choice)
            {
                int n = Choices.Length;
                Value = ((Value + dir) % n + n) % n;
            }
            else if (Kind == MenuItemKind.Slider)
                SetSlider(Value + dir * Step);
        }

        public void SetSlider(int v)
        {
            if (v < Min) v = Min;
            if (v > Max) v = Max;
            Value = v;
        }

        // Slider value at virtual x on the bar (mouse-x proportional, as the original's drag).
        public int SliderValueAt(float x)
        {
            float t = (x - ValueRect.X0) / ValueRect.Width;
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            return Min + (int)(t * (Max - Min) + 0.5f);
        }
    }
}
