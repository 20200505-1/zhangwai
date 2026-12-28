using System;
using System.Collections.Generic;
using PeripheralBattery;

internal static class BudsProtocolSelfTest
{
    private static int _fail;
    private static int _pass;

    private static byte[] Hex(string s)
    {
        List<byte> list = new List<byte>();
        string clean = s.Replace(" ", "").Replace("\n", "").Replace("\r", "");
        for (int i = 0; i + 1 < clean.Length; i += 2)
            list.Add(Convert.ToByte(clean.Substring(i, 2), 16));
        return list.ToArray();
    }

    private static string ToHex(byte[] b)
    {
        return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
    }

    private static void Check(string name, bool ok, string detail)
    {
        if (ok) _pass++;
        else { _fail++; Console.WriteLine("FAIL " + name + " :: " + detail); }
    }

    private static BudsFrame Parse(string hex)
    {
        byte[] raw = Hex(hex);
        BudsFrame f;
        if (!HuaweiBudsProtocol.TryParseFrame(raw, 0, raw.Length, out f))
        {
            Console.WriteLine("PARSE FAIL " + hex);
            return new BudsFrame();
        }
        return f;
    }

    private static int Main()
    {
        // 帧构建：与 OpenFreebuds 真实抓包/测试样例逐字节比对
        Check("battery-read-build",
            ToHex(HuaweiBudsProtocol.BuildRead(0x01, 0x08, 1, 2, 3)) == "5a0009000108010002000300fbb9",
            ToHex(HuaweiBudsProtocol.BuildRead(0x01, 0x08, 1, 2, 3)));
        Check("autopause-set-build",
            ToHex(HuaweiBudsProtocol.BuildFrame(0x2b, 0x10, BudsTlv.Byte(1, 1))) == "5a0006002b10010101a956",
            ToHex(HuaweiBudsProtocol.BuildFrame(0x2b, 0x10, BudsTlv.Byte(1, 1))));
        Check("longtap-anc-write-build",
            ToHex(HuaweiBudsProtocol.BuildFrame(0x2b, 0x18, BudsTlv.Byte(2, 4))) == "5a0006002b180201042560",
            ToHex(HuaweiBudsProtocol.BuildFrame(0x2b, 0x18, BudsTlv.Byte(2, 4))));
        Check("longtap-off-write-build",
            ToHex(HuaweiBudsProtocol.BuildFrame(0x2b, 0x16, BudsTlv.SignedByte(1, -1))) == "5a0006002b160101ff801e",
            ToHex(HuaweiBudsProtocol.BuildFrame(0x2b, 0x16, BudsTlv.SignedByte(1, -1))));
        Check("swipe-off-write-build",
            ToHex(HuaweiBudsProtocol.BuildFrame(0x2b, 0x1e, new BudsTlv(1, new byte[] { 0xff }), new BudsTlv(2, new byte[] { 0xff }))) == "5a0009002b1e0101ff0201ff9d9b",
            ToHex(HuaweiBudsProtocol.BuildFrame(0x2b, 0x1e, new BudsTlv(1, new byte[] { 0xff }), new BudsTlv(2, new byte[] { 0xff }))));

        // 帧解析 + 字段映射
        HuaweiBudsState s = new HuaweiBudsState();
        BudsFrame bat = Parse("5a0014000108010140020310203003030001000402140a1461");
        Check("battery-parse", HuaweiBudsProtocol.ApplyBattery(s, bat) && s.Left == 0x10 && s.Right == 0x20 && s.Case == 0x30 && s.RightCharging && !s.LeftCharging, s.BatteryDetail());

        HuaweiBudsState anc = new HuaweiBudsState();
        // 用 BuildFrame 校验 ANC 读写语义
        byte[] ancFrameBytes = HuaweiBudsProtocol.BuildFrame(0x2b, 0x2a, new BudsTlv(1, new byte[] { 0x02, 0x01 }));
        BudsFrame anc2;
        HuaweiBudsProtocol.TryParseFrame(ancFrameBytes, 0, ancFrameBytes.Length, out anc2);
        Check("anc-parse", HuaweiBudsProtocol.ApplyAnc(anc, anc2) && anc.AncMode == 1 && anc.AncCancelLevel == 2, anc.AncMode + "/" + anc.AncCancelLevel);

        HuaweiBudsState lt = new HuaweiBudsState();
        HuaweiBudsProtocol.ApplyLongTap(lt, Parse("5a001f002b1701010a02010a030d000102030405060708090a0e0f040100060200ff520c"));
        HuaweiBudsProtocol.ApplyLongTapAnc(lt, Parse("5a0015002b19010102020102030a0102030405060708090a7d45"));
        Check("longtap-parse", lt.LongTapLeft == 10 && lt.LongTapRight == 10 && lt.NoiseCycleLeft == 2 && lt.NoiseCycleRight == 2,
            lt.LongTapLeft + "/" + lt.LongTapRight + "/" + lt.NoiseCycleLeft + "/" + lt.NoiseCycleRight);

        HuaweiBudsState sw = new HuaweiBudsState();
        HuaweiBudsProtocol.ApplySwipe(sw, Parse("5a000a002b1f010100030200ff9e79"));
        Check("swipe-parse", sw.SwipeGesture == 0, sw.SwipeGesture.ToString());

        HuaweiBudsState ap = new HuaweiBudsState();
        ap.AutoPause = true;
        HuaweiBudsProtocol.ApplyAutoPause(ap, Parse("5a0006002b11010100cfc3"));
        Check("autopause-parse", ap.AutoPause == false, ap.AutoPause.ToString());

        HuaweiBudsState eq = new HuaweiBudsState();
        byte[] eqBytes = HuaweiBudsProtocol.BuildFrame(0x2b, 0x4a, new BudsTlv(2, new byte[] { 0x02 }), new BudsTlv(3, new byte[] { 0x01, 0x02, 0x03 }));
        BudsFrame eqf;
        HuaweiBudsProtocol.TryParseFrame(eqBytes, 0, eqBytes.Length, out eqf);
        Check("eq-parse", HuaweiBudsProtocol.ApplyEq(eq, eqf) && eq.EqPreset == 2, eq.EqPreset.ToString());

        HuaweiBudsState q = new HuaweiBudsState();
        byte[] qBytes = HuaweiBudsProtocol.BuildFrame(0x2b, 0xa3, new BudsTlv(2, new byte[] { 0x01 }));
        BudsFrame qf;
        HuaweiBudsProtocol.TryParseFrame(qBytes, 0, qBytes.Length, out qf);
        Check("quality-parse", HuaweiBudsProtocol.ApplyQuality(q, qf) && q.QualityPref == 1, q.QualityPref.ToString());

        // 损坏 CRC 必须拒绝
        byte[] bad = Hex("5a0006002b11010100cfc4");
        BudsFrame bf;
        Check("bad-crc-rejected", !HuaweiBudsProtocol.TryParseFrame(bad, 0, bad.Length, out bf), "accepted bad crc");

        Console.WriteLine("PASS=" + _pass + " FAIL=" + _fail);
        return _fail == 0 ? 0 : 1;
    }
}