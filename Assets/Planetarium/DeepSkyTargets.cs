using System;
using System.Globalization;
using UnityEngine;

namespace Planetarium
{
    internal static class DeepSkyTargets
    {
        internal sealed class Target
        {
            internal readonly string Name;
            internal readonly string Code;
            internal readonly string Kind;
            internal readonly string Credit;
            internal readonly Vector3 Direction;
            internal readonly Vector2 Footprint;
            internal readonly bool CircularPlate;
            internal readonly float NorthLeft;
            internal readonly string[] Identifiers;
            internal readonly float Gain;
            internal readonly Vector2 ReferencePixel;
            internal readonly Vector2 AxisSign;
            internal Vector2 TangentHalf => HasAvm ? Footprint * (Mathf.Deg2Rad * 0.5f) :
                new Vector2(Mathf.Tan(Footprint.x * Mathf.Deg2Rad * 0.5f), Mathf.Tan(Footprint.y * Mathf.Deg2Rad * 0.5f));
            internal readonly bool HasAvm;
            internal readonly bool HasDetail;

            internal Target(string name, string code, string kind, float ra, float declination,
                Vector2 arcMinutes, float northLeft, float gain, string credit,
                bool circularPlate = false, Vector2? reference = null, Vector2? axisSign = null,
                string[] identifiers = null, bool hasDetail = false)
            {
                Name = name;
                Code = code;
                Kind = kind;
                Credit = credit;
                Direction = SkyCatalogue.EquatorialDirection(ra, declination);
                Footprint = arcMinutes / 60f;
                CircularPlate = circularPlate;
                NorthLeft = northLeft;
                Identifiers = identifiers ?? new[] { code };
                Gain = gain;
                HasAvm = reference.HasValue;
                HasDetail = hasDetail;
                ReferencePixel = reference ?? Vector2.one * 0.5f;
                AxisSign = axisSign ?? Vector2.one;
            }
        }

        private static readonly string[] Geometry = Resources.Load<TextAsset>("DeepSky/PlateAvm").text.Split('\n');

        private static Target FromAvm(string name, string code, string kind,
            float gain, string credit, bool circular = false, string[] identifiers = null, bool hasDetail = false)
        {
            string line = Array.Find(Geometry, item => item.StartsWith(code + "\t", StringComparison.Ordinal));
            string[] fields = line.Split('\t');
            float Value(int index) => float.Parse(fields[index], CultureInfo.InvariantCulture);
            return new Target(name, code, kind, Value(1), Value(2), new Vector2(Value(3), Value(4)),
                Value(5), gain, credit, circular,
                new Vector2(Value(6), Value(7)), new Vector2(Value(8), Value(9)), identifiers, hasDetail);
        }

        private static Target FromDss(string name, string code, string kind, float gain, params string[] identifiers) =>
            FromAvm(name, code, kind, gain, "Digitized Sky Survey, STScI/NASA; color and HiPS by CDS / CC BY-NC-SA 4.0",
                identifiers: identifiers.Length == 0 ? null : identifiers,
                hasDetail: code is "IC2177" or "M24" or "NGC6231" or "IC1396" or
                    "NGC7000" or "IC1805" or "IC1318" or "IC4604");

        // Astrometry calibrates each photograph independently of its catalogue targets.
        internal static readonly Target[] Targets =
        {
            FromAvm("猎户座大星云", "M42", "发射星云", 1.10f,
                "ESO/Igor Chekalin / CC BY 4.0",
                identifiers: new[] { "M42", "M43" }),
            FromAvm("武仙座球状星团", "M13", "球状星团", 0.91f,
                "ESA/Hubble, Digitized Sky Survey 2. Acknowledgement: D. De Martin / CC BY 4.0", true),
            FromAvm("仙女座星系", "M31", "旋涡星系", 0.78f,
                "ESA/Hubble & Digitized Sky Survey 2. Acknowledgment: Davide De Martin (ESA/Hubble) / CC BY 4.0",
                identifiers: new[] { "M31", "M32", "M110" }, hasDetail: true),
            FromAvm("昴宿星团", "M45", "疏散星团与反射星云", 0.92f,
                "NOIRLab/NSF/AURA/T.A. Rector (University of Alaska Anchorage), R. Cool (University of Arizona) and WIYN"),
            FromAvm("天蝎座疏散星团", "M7", "疏散星团", 0.55f, "ESO / CC BY 4.0"),
            FromAvm("礁湖星云", "M8", "发射星云 · 近红外影像", 0.72f,
                "ESO/VVV. Acknowledgment: Cambridge Astronomical Survey Unit / CC BY 4.0"),
            FromAvm("涡状星系", "M51", "旋涡星系", 0.79f,
                "NASA, ESA, S. Beckwith (STScI), and The Hubble Heritage Team (STScI/AURA) / CC BY 4.0"),
            FromAvm("环状星云", "M57", "行星状星云", 0.81f,
                "NASA, ESA, and C. Robert O’Dell (Vanderbilt University) / CC BY 4.0", true),
            FromAvm("半人马座球状星团", "NGC5139", "球状星团", 0.57f,
                "ESO/INAF-VST/OmegaCAM. Acknowledgement: A. Grado, L. Limatola/INAF-Capodimonte Observatory / CC BY 4.0"),
            FromAvm("蟹状星云", "M1", "超新星遗迹", 0.86f,
                "NASA, ESA and Allison Loll/Jeff Hester (Arizona State University). Acknowledgement: Davide De Martin (ESA/Hubble) / CC BY 4.0"),
            FromAvm("三裂星云", "M20", "发射与反射星云", 0.81f, "ESO/Gábor Tóth / CC BY 4.0"),
            FromAvm("鹰状星云与欧米茄星云", "EagleOmega", "可见光巡天影像", 0.63f, "ESO / CC BY 4.0",
                identifiers: new[] { "M16", "M17" }, hasDetail: true),
            FromAvm("猫爪星云与龙虾星云", "ScorpiusNebulae", "可见光巡天影像", 0.68f, "ESO / CC BY 4.0",
                identifiers: new[] { "NGC6334", "NGC6357" }),
            FromAvm("玫瑰星云", "NGC2237", "发射星云", 0.76f,
                "CTIO/NOIRLab/DOE/NSF/AURA. Image Processing: T.A. Rector (University of Alaska Anchorage/NSF NOIRLab), D. de Martin & M. Zamani (NSF NOIRLab) / CC BY 4.0",
                identifiers: new[] { "NGC2237", "NGC2244", "NGC2238", "NGC2239", "NGC2246" }),
            FromAvm("东面纱星云", "NGC6992", "超新星遗迹", 0.72f,
                "N.A.Sharp, REU program/NOIRLab/NSF/AURA / CC BY 4.0", identifiers: new[] { "NGC6992", "NGC6995" }),
            FromAvm("西面纱星云", "NGC6960", "超新星遗迹", 0.76f,
                "T. A. Rector/University of Alaska Anchorage and WIYN/NOIRLab/NSF/AURA / CC BY 4.0"),
            FromDss("北美洲星云与鹈鹕星云", "NGC7000", "发射星云", 0.59f, "NGC7000", "IC5070"),
            FromAvm("三角座星系", "M33", "旋涡星系", 0.77f,
                "ESO / CC BY 4.0"),
            FromAvm("波德星系", "M81", "旋涡星系", 0.76f,
                "NASA, ESA and the Hubble Heritage Team (STScI/AURA). Acknowledgment: A. Zezas and J. Huchra (Harvard-Smithsonian Center for Astrophysics) / CC BY 4.0"),
            FromAvm("雪茄星系", "M82", "星暴星系", 0.76f,
                "NASA, ESA and the Hubble Heritage Team (STScI/AURA). Acknowledgment: J. Gallagher (University of Wisconsin), M. Mountain (STScI) and P. Puxley (NSF). / CC BY 4.0"),
            FromAvm("风车星系", "M101", "旋涡星系", 0.79f,
                "Image: European Space Agency & NASA. Acknowledgements: Project Investigators for the original Hubble data: K.D. Kuntz (GSFC), F. Bresolin (University of Hawaii), J. Trauger (JPL), J. Mould (NOAO), and Y.-H. Chu (University of Illinois, Urbana). Image processing: Davide De Martin (ESA/Hubble). CFHT image: Canada-France-Hawaii Telescope/J.-C. Cuillandre/Coelum. NOAO image: George Jacoby, Bruce Bohannan, Mark Hanna/NOAO/AURA/NSF / CC BY 4.0"),
            FromAvm("草帽星系", "M104", "旋涡星系", 0.80f,
                "NASA/ESA and The Hubble Heritage Team (STScI/AURA) / CC BY 4.0"),
            FromAvm("南风车星系", "M83", "棒旋星系", 0.73f,
                "NASA, ESA, and the Hubble Heritage Team (STScI/AURA). Acknowledgement: William Blair (Johns Hopkins University) / CC BY 4.0"),
            FromAvm("幻影星系", "M74", "旋涡星系", 0.71f,
                "ESA/Hubble & NASA, R. Chandar / CC BY 4.0"),
            FromAvm("向日葵星系局部", "M63", "旋涡星系", 0.70f,
                "ESA/Hubble & NASA / CC BY 4.0"),
            FromAvm("马头星云", "B33", "暗星云 · 近红外影像", 0.76f,
                "NASA, ESA, and the Hubble Heritage Team (AURA/STScI) / CC BY 4.0"),
            FromAvm("猎户座反射星云", "M78", "反射星云", 0.68f,
                "ESO/Igor Chekalin / CC BY 4.0"),
            FromAvm("哑铃星云", "M27", "行星状星云", 0.82f,
                "Michael Pierce, Robert Berrington (Indiana University), Nigel Sharp, Mark Hanna (NOAO)/WIYN/NSF / CC BY 4.0"),
            FromAvm("螺旋星云", "NGC7293", "行星状星云", 0.79f,
                "ESO / CC BY 4.0"),
            FromAvm("加利福尼亚星云", "NGC1499", "发射星云", 0.72f,
                "KPNO/NOIRLab/NSF/AURA/Adam Block / CC BY 4.0"),
            FromAvm("船底座大星云", "NGC3372", "发射星云 · 近红外影像", 0.66f,
                "ESO/J. Emerson/M. Irwin/J. Lewis / CC BY 4.0"),
            FromAvm("英仙座双星团", "DoublePerseus", "疏散星团", 0.58f,
                "N.A.Sharp/NOIRLab/NSF/AURA / CC BY 4.0",
                identifiers: new[] { "C14", "NGC869", "NGC884" }),
            FromAvm("野鸭星团", "M11", "疏散星团", 0.59f,
                "ESO / CC BY 4.0"),
            FromAvm("船尾座双星团", "M46M47", "疏散星团", 0.56f,
                "ESO/Digitized Sky Survey 2. Acknowledgement: Davide De Martin / CC BY 4.0",
                identifiers: new[] { "M46", "M47" }),
            FromAvm("天蝎座球状星团 M4", "M4", "球状星团", 0.62f,
                "ESO. Acknowledgement: ESO Imaging Survey / CC BY 4.0"),
            FromAvm("人马座球状星团核心", "M22", "球状星团", 0.62f,
                "ESA/Hubble & NASA / CC BY 4.0"),
            FromAvm("杜鹃座球状星团", "NGC104", "球状星团 · 近红外影像", 0.62f,
                "ESO/M.-R. Cioni/VISTA Magellanic Cloud survey. Acknowledgment: Cambridge Astronomical Survey Unit / CC BY 4.0"),
            FromAvm("许愿井星团", "NGC3532", "疏散星团", 0.55f,
                "ESO/G. Beccari / CC BY 4.0"),
            FromAvm("珠宝盒星团", "NGC4755", "疏散星团", 0.63f,
                "ESO / CC BY 4.0"),
            FromDss("双子座星团 M35", "M35", "疏散星团", 0.58f, "M35", "NGC2158"),
            FromDss("蜂巢星团", "M44", "疏散星团", 0.52f),
            FromDss("天鹅座星团 M39", "M39", "疏散星团", 0.55f),
            FromDss("御夫座星团 M36", "M36", "疏散星团", 0.55f),
            FromDss("御夫座星团 M37", "M37", "疏散星团", 0.58f),
            FromDss("御夫座星团 M38", "M38", "疏散星团", 0.55f, "M38", "NGC1907"),
            FromDss("圣诞树星团与锥状星云", "NGC2264", "疏散星团与发射星云", 0.59f),
            FromDss("火焰星云", "NGC2024", "发射星云", 0.58f),
            FromDss("海鸥星云", "IC2177", "发射星云", 0.57f),
            FromDss("火焰之星与蝌蚪星云", "IC405", "发射星云", 0.57f, "IC405", "IC410"),
            FromDss("象鼻星云所在的 IC 1396", "IC1396", "发射星云", 0.57f),
            FromDss("心脏星云与灵魂星云", "IC1805", "发射星云", 0.57f, "IC1805", "IC1848"),
            FromDss("吃豆人星云", "NGC281", "发射星云", 0.59f),
            FromDss("蝴蝶星团", "M6", "疏散星团", 0.56f),
            FromDss("人马座小星云", "M24", "银河恒星云", 0.46f),
            FromDss("天坛座星团与 NGC 6188", "NGC6193", "疏散星团与发射星云", 0.58f, "NGC6193", "NGC6188"),
            FromDss("北方珠宝盒与虾星云", "NGC6231", "疏散星团与发射星云", 0.55f, "NGC6231", "IC4628"),
            FromDss("南方昴宿星团", "IC2602", "疏散星团", 0.54f),
            FromDss("船帆座星团 IC 2391", "IC2391", "疏散星团", 0.53f),
            FromDss("宝石星团", "NGC3293", "疏散星团", 0.56f),
            FromDss("蜘蛛星云", "NGC2070", "发射星云", 0.61f),
            FromDss("奔跑的鸡星云", "IC2944", "发射星云", 0.58f),
            FromDss("南方蜂巢星团", "NGC2516", "疏散星团", 0.56f),
            FromDss("蛇夫座 ρ 星云复合体", "IC4604", "反射星云", 0.52f, "IC4604", "IC4603"),
            FromDss("大犬座星团 M41", "M41", "疏散星团", 0.57f),
            FromDss("英仙座星团 M34", "M34", "疏散星团", 0.55f),
            FromDss("长蛇座星团 M48", "M48", "疏散星团", 0.55f),
            FromDss("麒麟座星团 M50", "M50", "疏散星团", 0.56f),
            FromDss("船尾座星团 M93", "M93", "疏散星团", 0.57f),
            FromDss("人马座星团 M23", "M23", "疏散星团", 0.56f),
            FromDss("人马座星团 M25", "M25", "疏散星团", 0.55f),
            FromDss("船尾座星团 NGC 2451", "NGC2451", "疏散星团", 0.53f),
            FromDss("船帆座星团 NGC 2547", "NGC2547", "疏散星团", 0.56f),
            FromDss("船尾座星团 NGC 2477", "NGC2477", "疏散星团", 0.58f),
            FromDss("猫头鹰星团", "NGC457", "疏散星团", 0.55f),
            FromDss("仙后座星团 NGC 663", "NGC663", "疏散星团", 0.55f),
            FromDss("蛇夫座星团 NGC 6633", "NGC6633", "疏散星团", 0.55f),
            FromDss("巨蛇座星团 IC 4756", "IC4756", "疏散星团", 0.54f),
            FromDss("猎犬座球状星团 M3", "M3", "球状星团", 0.58f),
            FromDss("巨蛇座球状星团 M5", "M5", "球状星团", 0.58f),
            FromDss("飞马座球状星团 M15", "M15", "球状星团", 0.58f),
            FromDss("人马座球状星团 M55", "M55", "球状星团", 0.57f),
            FromDss("大犬座星团 NGC 2362", "NGC2362", "疏散星团", 0.55f),
            FromDss("蛇夫座星团 IC 4665", "IC4665", "疏散星团", 0.53f),
            FromDss("天鹅座 γ 星云区", "IC1318", "发射星云", 0.52f, "IC1318", "NGC6910"),
        };

        internal static int IndexOf(string code) => Array.FindIndex(Targets, target => target.Code == code);
    }
}
