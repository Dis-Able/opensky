"""Extract the naked-eye catalog and stick-figure edges used by the Unity app."""

import argparse
import csv
import gzip
import json
import math
from pathlib import Path


# HYG 4.0 leaves the Hipparcos ID blank for the named component of Alula Australis.
# WDS 11182+3132 identifies HD 98231 as HIP 55203.
HIP_BY_HD = {"98231": 55203}


CONSTELLATION_NAMES = dict(line.split() for line in '''And 仙女座
Ant 唧筒座
Aps 天燕座
Aql 天鹰座
Aqr 宝瓶座
Ara 天坛座
Ari 白羊座
Aur 御夫座
Boo 牧夫座
CMa 大犬座
CMi 小犬座
CVn 猎犬座
Cae 雕具座
Cam 鹿豹座
Cap 摩羯座
Car 船底座
Cas 仙后座
Cen 半人马座
Cep 仙王座
Cet 鲸鱼座
Cha 蝘蜓座
Cir 圆规座
Cnc 巨蟹座
Col 天鸽座
Com 后发座
CrA 南冕座
CrB 北冕座
Crt 巨爵座
Cru 南十字座
Crv 乌鸦座
Cyg 天鹅座
Del 海豚座
Dor 剑鱼座
Dra 天龙座
Equ 小马座
Eri 波江座
For 天炉座
Gem 双子座
Gru 天鹤座
Her 武仙座
Hor 时钟座
Hya 长蛇座
Hyi 水蛇座
Ind 印第安座
LMi 小狮座
Lac 蝎虎座
Leo 狮子座
Lep 天兔座
Lib 天秤座
Lup 豺狼座
Lyn 天猫座
Lyr 天琴座
Men 山案座
Mic 显微镜座
Mon 麒麟座
Mus 苍蝇座
Nor 矩尺座
Oct 南极座
Oph 蛇夫座
Ori 猎户座
Pav 孔雀座
Peg 飞马座
Per 英仙座
Phe 凤凰座
Pic 绘架座
PsA 南鱼座
Psc 双鱼座
Pup 船尾座
Pyx 罗盘座
Ret 网罟座
Scl 玉夫座
Sco 天蝎座
Sct 盾牌座
Ser 巨蛇座
Sex 六分仪座
Sge 天箭座
Sgr 人马座
Tau 金牛座
Tel 望远镜座
TrA 南三角座
Tri 三角座
Tuc 杜鹃座
UMa 大熊座
UMi 小熊座
Vel 船帆座
Vir 室女座
Vol 飞鱼座
Vul 狐狸座'''.splitlines())
STAR_ALIASES = dict(line.split() for line in '''Sirius 天狼星
Canopus 老人星
Arcturus 大角星
Vega 织女星
Capella 五车二
Rigel 参宿七
Procyon 南河三
Betelgeuse 参宿四
Achernar 水委一
Hadar 马腹一
Altair 牛郎星
Acrux 十字架二
Aldebaran 毕宿五
Antares 心宿二
Spica 角宿一
Pollux 北河三
Fomalhaut 北落师门
Deneb 天津四
Regulus 轩辕十四
Castor 北河二
Polaris 北极星
Dubhe 天枢
Merak 天璇
Phecda 天玑
Megrez 天权
Alioth 玉衡
Mizar 开阳
Alkaid 摇光
Alpheratz 壁宿二
Alnilam 参宿二
Alnitak 参宿一
Mintaka 参宿三
Bellatrix 参宿五
Saiph 参宿六
Alcyone 昴宿六
Mimosa 十字架三
Gacrux 十字架一
Shaula 尾宿八'''.splitlines())


def constellation_edges(culture):

    edges = set()
    for constellation in culture["constellations"]:
        for chain in constellation["lines"]:
            edges.update(tuple(sorted((a, b))) for a, b in zip(chain, chain[1:]) if a != b)
    return sorted(edges)


def export(hyg, culture, output):
    with culture.open(encoding="utf-8") as stream:
        definitions = json.load(stream)
    edges = constellation_edges(definitions)
    endpoints = {identifier for edge in edges for identifier in edge}
    stars = []
    hip_to_index = {}
    with gzip.open(hyg, "rt", encoding="utf-8", newline="") as stream:
        for row in csv.DictReader(stream):
            if row["id"] == "0" or not row["mag"] or not row["ra"] or not row["dec"]:
                continue
            hip = int(row["hip"]) if row["hip"] else HIP_BY_HD.get(row["hd"])
            magnitude = float(row["mag"])
            ra = float(row["ra"])
            dec = float(row["dec"])
            if not all(math.isfinite(value) for value in (magnitude, ra, dec)):
                continue
            if magnitude > 6.5 and hip not in endpoints:
                continue
            color = float(row["ci"] or 0.65)
            designation = f"HIP {hip}" if hip else f"HYG {row['id']}"
            name = " ".join((row["proper"] or row["bf"] or designation).split())
            if hip is not None and (hip not in hip_to_index or magnitude < stars[hip_to_index[hip]][2]):
                hip_to_index[hip] = len(stars)
            proper = " ".join(row["proper"].split())
            label = STAR_ALIASES.get(proper, proper)
            distance = float(row["dist"] or 0)
            distance = distance if math.isfinite(distance) and 0 < distance < 100000 else 0
            spectrum = " ".join(row["spect"].split())
            stars.append((ra, dec, magnitude, color, name, designation, label, distance, spectrum))

    output.mkdir(parents=True, exist_ok=True)
    with (output / "HygBrightStars.txt").open("w", encoding="utf-8", newline="\n") as stream:
        for ra, dec, magnitude, color, name, designation, label, distance, spectrum in stars:
            stream.write(f"{ra:.7f}\t{dec:.7f}\t{magnitude:.2f}\t{color:.3f}\t{name}\t{designation}"
                         f"\t{label}\t{distance:.5f}\t{spectrum}\n")

    matched = 0
    with (output / "ModernIauLines.txt").open("w", encoding="utf-8", newline="\n") as stream:
        for a, b in edges:
            if a in hip_to_index and b in hip_to_index:
                stream.write(f"{hip_to_index[a]}\t{hip_to_index[b]}\n")
                matched += 1

    with (output / "ConstellationNames.txt").open("w", encoding="utf-8", newline="\n") as stream:
        for constellation in definitions["constellations"]:
            abbreviation = constellation["id"].split()[-1]
            latin = constellation["common_name"]["native"]
            name = CONSTELLATION_NAMES.get(abbreviation, latin)
            figures = ([[chain] for chain in constellation["lines"]] if abbreviation == "Ser"
                       else [constellation["lines"]])
            for figure in figures:
                indices = sorted({hip_to_index[hip] for chain in figure for hip in chain if hip in hip_to_index})
                if indices:
                    stream.write(f"{name}\t" + "\t".join(map(str, indices)) + "\n")

    print(f"{len(stars)} catalog entries, {matched}/{len(edges)} matched constellation edges.")
    if matched < len(edges):
        print("Unmatched Hipparcos references:", sorted(endpoints - hip_to_index.keys()))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("hyg", type=Path)
    parser.add_argument("culture", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    export(args.hyg, args.culture, args.output)
