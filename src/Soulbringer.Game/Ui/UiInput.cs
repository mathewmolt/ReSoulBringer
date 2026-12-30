// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Ui
{
    // One frame of UI input, already mapped to the virtual space by the platform layer. Key fields are edges
    // (pressed this frame); PointerDown is the held state of the left button.
    public struct UiInput
    {
        public float PointerX, PointerY;
        public bool PointerMoved;
        public bool Click;
        public bool PointerDown;
        public bool RightClick;     // right button pressed this frame (item info screen)
        public bool LeftAlt;        // held: show clickable ground-item names
        public bool Shift;          // held: the inventory's take-one-from-a-stack modifier (config byte 0x202f549)
        public float Seconds;       // real time of this frame (press-and-hold drag start)
        public int Wheel;
        public bool PageUp, PageDown;
        public bool Up, Down, Left, Right, Enter, Escape;
        public int PanX, PanY;       // held WASD / arrows: -1, 0 or 1 per axis (left/up negative); the map's key pan
        public bool Backspace, Delete, Home, End;
        public int Digit;            // a digit key pressed this frame: 1..9 = keys 1..9, 10 = key 0; 0 none (combo screen tabs)
        public string Text;          // platform TextInput characters collected this frame
    }
}
