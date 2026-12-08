using System.Runtime.InteropServices;

namespace XrShift.App;

/// <summary>
/// Reads an Xbox-style game controller through Windows' XInput, for driving XrShift from the sofa. Games read the
/// same controller, so XrShift only listens for one chord nobody presses by accident: View and Menu together. That
/// opens the quick menu in the glasses; while it is open the d-pad or left stick moves along it, A picks, B closes.
/// Polled on the window thread; a controller that is not there is only looked for every two seconds, because asking
/// XInput about an empty slot is slow.
/// </summary>
internal sealed class Gamepad
{
    [StructLayout(LayoutKind.Sequential)]
    struct XInputState
    {
        public uint Packet;
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short LeftX, LeftY, RightX, RightY;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    static extern int GetState(int user, out XInputState state);

    [Flags]
    public enum Buttons : ushort
    {
        None = 0, Up = 0x1, Down = 0x2, Left = 0x4, Right = 0x8, Menu = 0x10, View = 0x20,
        LeftStick = 0x40, RightStick = 0x80, LeftBumper = 0x100, RightBumper = 0x200, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000,
    }

    int _user = -1;
    double _lookedAt = -10;
    Buttons _held;
    bool _available = true;

    /// <summary>Buttons that went down since the last poll. The left stick pushed past halfway counts as the d-pad.</summary>
    public Buttons Pressed { get; private set; }
    public bool Connected => _user >= 0;

    public void Poll(double now)
    {
        Pressed = Buttons.None;
        if (!_available) return;
        try
        {
            if (_user < 0)
            {
                if (now - _lookedAt < 2) return;
                _lookedAt = now;
                for (int i = 0; i < 4 && _user < 0; i++)
                    if (GetState(i, out _) == 0) { _user = i; Log.Line($"Game controller found (slot {i + 1}): View + Menu together opens XrShift's menu in the glasses."); }
                if (_user < 0) return;
            }
            if (GetState(_user, out XInputState state) != 0)
            {
                _user = -1;
                _held = Buttons.None;
                return;
            }
            var now_ = (Buttons)state.Buttons;
            const short Push = 16000;
            if (state.LeftX < -Push) now_ |= Buttons.Left;
            if (state.LeftX > Push) now_ |= Buttons.Right;
            if (state.LeftY > Push) now_ |= Buttons.Up;
            if (state.LeftY < -Push) now_ |= Buttons.Down;
            Pressed = now_ & ~_held;
            _held = now_;
        }
        catch (DllNotFoundException)
        {
            _available = false; // a Windows without XInput: no controller support, nothing else changes
        }
    }

    public bool Holding(Buttons b) => (_held & b) == b;
}
