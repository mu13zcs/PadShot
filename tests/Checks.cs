using System;

// Synthetic reports only. No device, running game or keyboard input is needed.
static class Checks {
    static int count;
    static void Expect(bool ok, string name) {
        if (!ok) throw new Exception(name);
        ++count;
    }
    static void Main() {
        var action = new Trigger(true, Trigger.Sticks, 180);
        Expect(!action.Step(0xc000, 0), "ignore buttons held at launch");
        Expect(!action.Step(0, 1), "arm");
        Expect(!action.Step(0x4000, 3), "one stick only");
        Expect(!action.Step(0xc000, 40), "begin chord");
        Expect(!action.Step(0xc000, 219), "short hold");
        Expect(action.Step(0xc000, 220), "hold threshold");
        Expect(!action.Step(0xc000, 1900), "no repeats");
        Expect(!action.Step(0x8000, 2000), "partial release");
        Expect(!action.Step(0xc000, 2200), "no retrigger on partial release");
        Expect(!action.Step(0, 3000), "release both");
        Expect(!action.Step(0xc000, 3010), "second chord");
        Expect(action.Step(0xc000, 3200), "second screenshot");
        action.Reset();
        Expect(!action.Step(0xc000, 4000), "reconnect while held");
        Expect(!Gate.MatchGame(@"C:\lib\game", @"C:\lib\game2\shot.exe"), "sibling directory");
        Expect(Gate.MatchGame(@"C:\lib\game", @"c:\lib\game\bin\Game.exe"), "nested executable");
        Expect(!Gate.MatchGame(null, @"C:\Windows\explorer.exe"), "unknown game");
        uint bits;
        var b = new byte[64];
        b[0] = 1; b[8] = 8; b[9] = 0xc0;
        Expect(Trigger.Decode(true, b, out bits) && bits == Trigger.Sticks, "DualSense L3 + R3");
        b[9] = 0; b[10] = 2;
        Expect(Trigger.Decode(true, b, out bits) && bits == Trigger.Touch, "touchpad");
        Expect(!Trigger.Decode(false, b, out bits), "incorrect report type");
        b[0] = 2; b[1] = 0x25; b[8] = 0; b[10] = 4;
        Expect(Trigger.Decode(false, b, out bits) && bits == 0x40000, "vendor input");
        var single = new Trigger(false, bits, 0);
        Expect(!single.Step(0, 0) && single.Step(bits, 1) && !single.Step(bits, 2), "one shot per press");
        Expect(!Trigger.Decode(true, new byte[3], out bits), "short report");
        Console.WriteLine("{0} checks passed.", count);
    }
}
