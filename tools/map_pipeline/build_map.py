from __future__ import annotations

import argparse
import json
import math
import re
import zlib
from collections import Counter, defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
RAW_DIR = Path(__file__).resolve().parent / "raw"
MAP_OUT = ROOT / "src" / "SicakSoguk.Api" / "Maps" / "Packs" / "samsun_map.json"
TR_OUT = ROOT / "src" / "SicakSoguk.Api" / "Locales" / "Packs" / "samsun_tr.json"
EN_OUT = ROOT / "src" / "SicakSoguk.Api" / "Locales" / "Packs" / "samsun_en.json"

DISTRICTS = [("atakum", "Atakum"), ("ilkadim", "İlkadım"), ("canik", "Canik")]
COS_LAT = math.cos(math.radians(41.29))
CELL_DEG = 0.006  # ~660m arama hucresi
MAX_STREET_DIST_M = 600.0
GENERIC_NAMES = {
    "apartman", "apartmani", "apartmanı", "bina", "ev", "blok",
    "dukkan", "dükkan", "market", "site", "sitesi", "park", "cafe", "kafe",
}

SENSITIVE_AMENITIES = {
    "pharmacy", "hospital", "clinic", "doctors", "dentist",
    "school", "kindergarten", "police", "courthouse", "prison",
    "bank", "atm", "fuel", "place_of_worship", "social_facility",
}
SENSITIVE_BUILDINGS = {
    "hospital", "school", "kindergarten", "mosque", "church",
    "chapel", "military", "government", "civic",
}
SENSITIVE_NAME_RE = re.compile(
    r"(eczane|hastane|poliklinik|muayenehane|sağlık ocağı|sağlık merkezi|"
    r"ilkokul|ortaokul|lisesi|anaokulu|kolej|kreş|karakol|emniyet|jandarma|"
    r"askeri|kışla|cami|kilise|bankası|adliye|valilik|kaymakamlık|"
    r"vergi dairesi|belediye|müdürlüğü|müdürlük|başkanlığı|"
    r"\b(?:asm|ptt|sgk|atm|a101|bim|şok)\b)",
    re.IGNORECASE,
)

LABEL_POOLS = {
    "kafe": [
        ("Köşe Kafe", "Corner Cafe"),
        ("Cadde Kafe", "Street Cafe"),
        ("Bahçe Kafe", "Garden Cafe"),
        ("Teras Kafe", "Terrace Cafe"),
        ("Sakin Kafe", "Quiet Cafe"),
        ("Sahil Kafe", "Coastal Cafe"),
        ("Kahve Evi", "Coffee House"),
        ("Pastane & Kafe", "Bakery & Cafe"),
    ],
    "yemek": [
        ("Mahalle Lokantası", "Neighborhood Bistro"),
        ("Cadde Restoranı", "Street Restaurant"),
        ("Taş Fırın", "Stone Bakery"),
        ("Pide Salonu", "Flatbread House"),
        ("Köşe Büfe", "Corner Kiosk"),
        ("Ev Yemekleri", "Home Kitchen"),
        ("Çorba Evi", "Soup House"),
        ("Unlu Mamuller", "Pastry Shop"),
    ],
    "market": [
        ("Semt Marketi", "Corner Market"),
        ("Cadde Marketi", "Street Market"),
        ("Manav & Şarküteri", "Grocer & Deli"),
        ("Alışveriş Pasajı", "Shopping Arcade"),
        ("Çarşı Dükkanı", "Bazaar Shop"),
        ("Bakkal", "Local Grocery"),
        ("Kırtasiye", "Stationery Shop"),
        ("Kitabevi", "Bookstore"),
    ],
    "sinema": [
        ("Sinema Salonu", "Cinema"),
        ("Sahne Salonu", "Stage Hall"),
        ("Gösteri Merkezi", "Show Center"),
        ("Kültür Salonu", "Culture Hall"),
        ("Sanat Galerisi", "Art Gallery"),
        ("Fuaye Alanı", "Foyer Area"),
    ],
    "kultur": [
        ("Kütüphane", "Library"),
        ("Kültür Merkezi", "Cultural Center"),
        ("Toplantı Salonu", "Meeting Hall"),
        ("Okuma Salonu", "Reading Room"),
        ("Etüt Merkezi", "Study Center"),
        ("Sergi Salonu", "Exhibition Hall"),
        ("Eğitim Evi", "Learning Center"),
        ("Halk Evi", "Community Center"),
    ],
    "acik": [
        ("Mahalle Parkı", "Neighborhood Park"),
        ("Yeşil Alan", "Green Space"),
        ("Çocuk Parkı", "Kids Park"),
        ("Yürüyüş Parkı", "Walking Park"),
        ("Spor Alanı", "Sports Field"),
        ("Dinlenme Parkı", "Resting Park"),
        ("Çiçek Bahçesi", "Flower Garden"),
        ("Açık Alan", "Open Square"),
    ],
    "konut": [
        ("Apartman Bloğu", "Apartment Block"),
        ("Köşe Apartmanı", "Corner Residence"),
        ("Bahçeli Apartman", "Garden Apartments"),
        ("Site Bloğu", "Complex Block"),
        ("Konut Binası", "Residential Building"),
        ("Cadde Rezidansı", "Street Residence"),
        ("Aile Apartmanı", "Family Apartments"),
        ("Yüksek Blok", "Tower Block"),
    ],
    "genel": [
        ("Cadde İşyeri", "Street Business"),
        ("Köşe Dükkan", "Corner Shop"),
        ("Çarşı Alanı", "Market Stall"),
        ("Küçük Atölye", "Small Workshop"),
        ("Pasaj Katı", "Arcade Floor"),
        ("Ofis Binası", "Office Building"),
        ("Zemin Kat Mağaza", "Ground Floor Shop"),
        ("İş Merkezi", "Business Center"),
    ],
}

TEMPLATES = {
    "konut": [
        ("ust", "Üst Katlar", "Upper Floors", [
            ("sln", "Salon", "Living Room", [
                ("ktp", "Kitaplığın Arkası", "Behind the Bookshelf"),
                ("klt", "Koltuk Minderinin Altı", "Under the Sofa Cushion"),
            ]),
            ("mtf", "Mutfak", "Kitchen", [
                ("kvn", "Kavanoz Rafı", "Jar Shelf"),
                ("bzp", "Buzdolabının Üstü", "Top of the Fridge"),
            ]),
        ]),
        ("grs", "Giriş & Bahçe", "Entrance & Courtyard", [
            ("ant", "Bina Girişi", "Lobby", [
                ("pst", "Posta Kutusu", "Mailbox"),
                ("sks", "Merdiven Saksısı", "Stairwell Planter"),
            ]),
            ("bhr", "Site Bahçesi", "Courtyard", [
                ("bnk", "Çardak Bankı", "Gazebo Bench"),
                ("kpn", "Otopark Girişi", "Parking Gate"),
            ]),
        ]),
    ],
    "ticari": [
        ("icm", "İç Mekan", "Indoor Area", [
            ("ks", "Kasa Bölgesi", "Counter Area", [
                ("trm", "Termos Rafı", "Thermos Shelf"),
                ("mny", "Menü Panosu Arkası", "Behind the Menu Board"),
            ]),
            ("ms", "Oturma Alanı", "Seating Area", [
                ("ksm", "Pencere Kenarı Masa", "Window Table"),
                ("dvr", "Tablonun Arkası", "Behind the Wall Frame"),
            ]),
        ]),
        ("dsm", "Dış Mekan", "Outdoor Area", [
            ("trs", "Teras", "Terrace", [
                ("szm", "Şemsiye Ayağı", "Umbrella Stand"),
                ("cks", "Çiçek Saksısı", "Flower Pot"),
            ]),
            ("gvs", "Giriş Önü", "Front Entrance", [
                ("tbc", "Tabela Altı", "Under the Sign"),
                ("bsk", "Bisiklet Direği", "Bike Rack Post"),
            ]),
        ]),
    ],
    "kurum": [
        ("icb", "İç Bölüm", "Indoor Section", [
            ("krd", "Koridor", "Hallway", [
                ("pnk", "Duyuru Panosu Arkası", "Behind the Notice Board"),
                ("sbl", "Yangın Dolabı Yanı", "Beside the Fire Cabinet"),
            ]),
            ("bkl", "Bekleme Alanı", "Waiting Area", [
                ("klk", "Koltuk Sırasının Altı", "Under the Seating Row"),
                ("drg", "Broşürlük Rafı", "Brochure Rack"),
            ]),
        ]),
        ("dsa", "Dış Alan", "Outdoor Section", [
            ("grs", "Giriş Önü", "Main Entrance", [
                ("byl", "Giriş Tabelası Yanı", "Beside the Sign"),
                ("mrd", "Merdiven Kenarlığı", "Stair Railing"),
            ]),
            ("bah", "Bahçe & Otopark", "Yard & Parking", [
                ("tnm", "Yön Tabelası Arkası", "Behind the Signpost"),
                ("otb", "Bank Altı", "Under the Bench"),
            ]),
        ]),
    ],
    "acik": [
        ("mrk", "Merkez Alan", "Central Area", [
            ("hvz", "Çeşme / Havuz", "Fountain Area", [
                ("ktn", "Taş Kenarlık", "Stone Ledge"),
                ("lmb", "Aydınlatma Direği", "Lamp Post"),
            ]),
            ("yry", "Yürüyüş Yolu", "Walking Path", [
                ("bnk", "Ahşap Bank Altı", "Under the Wooden Bench"),
                ("ksk", "Büfe Yanı", "Beside the Kiosk"),
            ]),
        ]),
        ("knr", "Kenar & Oyun Alanı", "Activity Area", [
            ("ccl", "Oyun Grubu", "Playground", [
                ("kyd", "Kaydırak Altı", "Under the Slide"),
                ("slc", "Salıncak Direği", "Swing Post"),
            ]),
            ("agc", "Ağaçlık Köşe", "Shaded Trees", [
                ("ark", "Bank Arkası", "Behind the Bench"),
                ("kya", "Kaya Bloğu Yanı", "Beside the Boulder"),
            ]),
        ]),
    ],
}


def tr_lower(text: str) -> str:
    return text.replace("İ", "i").replace("I", "ı").lower()


def clean_text(text: str) -> str:
    return re.sub(r"\s+", " ", text).strip()


def normalize_mahalle_display(name: str) -> str:
    base = clean_text(name)
    low_base = tr_lower(base)
    for suffix in ("mahallesi", "mah.", "mah", "mh.", "mh"):
        if low_base.endswith(" " + suffix):
            base = base[: -(len(suffix) + 1)].strip(" -.,")
            low_base = tr_lower(base)
            break
    return f"{base} Mah." if base else clean_text(name)


def slugify(text: str, max_len: int = 10) -> str:
    table = str.maketrans("çğıöşü", "cgiosu")
    s = tr_lower(text).translate(table)
    s = re.sub(r"[^a-z0-9]+", "_", s).strip("_")
    return (s[:max_len].strip("_") or "x")


def norm_mahalle_key(text: str) -> str:
    s = tr_lower(clean_text(text))
    s = re.sub(r"\b(mahallesi|mah\.?|mh\.?)\b", "", s)
    s = re.sub(r"[^a-z0-9çğıöşü]+", " ", s)
    return re.sub(r"\s+", " ", s).strip()


def norm_street_key(text: str) -> str:
    s = tr_lower(clean_text(text))
    s = re.sub(r"\bblv\.?|\bbulv\.?", "bulvarı", s)
    s = re.sub(r"\bcad\.?|\bcd\.?", "caddesi", s)
    s = re.sub(r"\bsk\.?|\bsok\.?", "sokak", s)
    s = re.sub(r"\bsokağı\b", "sokak", s)
    s = re.sub(r"[^a-z0-9çğıöşü]+", " ", s)
    return re.sub(r"\s+", " ", s).strip()


def get_coords(el: dict) -> tuple[float, float] | None:
    if "lat" in el and "lon" in el:
        return float(el["lat"]), float(el["lon"])
    c = el.get("center")
    if isinstance(c, dict) and "lat" in c and "lon" in c:
        return float(c["lat"]), float(c["lon"])
    return None


def dist_m(lat1: float, lon1: float, lat2: float, lon2: float) -> float:
    dx = (lon2 - lon1) * 111320.0 * COS_LAT
    dy = (lat2 - lat1) * 111320.0
    return math.hypot(dx, dy)


def is_valid_place_name(name: str) -> bool:
    if len(name) < 3:
        return False
    low = tr_lower(name)
    if low in GENERIC_NAMES:
        return False
    if re.fullmatch(r"[\d\s\-./]+", name):
        return False
    return True


def is_sensitive_place(tags: dict, name: str) -> bool:
    a = tags.get("amenity", "")
    b = tags.get("building", "")
    if a in SENSITIVE_AMENITIES or b in SENSITIVE_BUILDINGS:
        return True
    if tags.get("healthcare") or tags.get("military") or tags.get("office") == "government":
        return True
    if SENSITIVE_NAME_RE.search(tr_lower(name)):
        return True
    return False


def classify_place(tags: dict, name: str) -> tuple[str, str, int]:
    low = tr_lower(name)
    b = tags.get("building", "")
    a = tags.get("amenity", "")
    l = tags.get("leisure", "")
    sh = tags.get("shop", "")

    if l in {"park", "garden", "stadium", "sports_centre", "fitness_centre"}:
        return "acik", "acik", 3
    if b in {"apartments", "residential", "dormitory", "house", "detached", "terrace"}:
        return "konut", "konut", 3
    if a == "cafe":
        return "kafe", "ticari", 3
    if a in {"restaurant", "fast_food", "bar", "pub"} or sh == "bakery":
        return "yemek", "ticari", 3
    if a in {"cinema", "theatre"}:
        return "sinema", "ticari", 3
    if a == "library" or b in {"public", "university"} or a == "university":
        return "kultur", "kurum", 3
    if sh or a in {"marketplace", "mall"}:
        return "market", "ticari", 3

    if re.search(r"\bapt\.?\b|\bsitesi\b|\byurdu\b|\byurt\b", low) or any(
        w in low for w in ("apartman", "konut", "evleri", "rezidans", "blokları")
    ):
        return "konut", "konut", 3
    if any(w in low for w in ("kafe", "cafe", "kahve", "coffee")):
        return "kafe", "ticari", 3
    if any(w in low for w in ("lokanta", "restoran", "restaurant", "fırın", "pastane", "pide", "büfe")):
        return "yemek", "ticari", 3
    if any(w in low for w in ("market", "avm", "pasaj", "çarşı", "kitabevi")):
        return "market", "ticari", 3
    if any(w in low for w in ("kütüphane", "kültür", "fakülte", "kampüs")):
        return "kultur", "kurum", 3
    if any(w in low for w in ("parkı", "sahil", "meydan", "millet bahçesi")):
        return "acik", "acik", 3

    if a or b in {"commercial", "retail", "office", "hotel"}:
        return "genel", "ticari", 2
    return "genel", "ticari", 1


def pick_label(subtype: str, used: set[str], seed_key: str) -> tuple[str, str]:
    pool = LABEL_POOLS[subtype]
    start = zlib.crc32(seed_key.encode("utf-8")) % len(pool)
    for offset in range(len(pool)):
        tr_lbl, en_lbl = pool[(start + offset) % len(pool)]
        if tr_lbl not in used:
            used.add(tr_lbl)
            return tr_lbl, en_lbl
    tr_base, en_base = pool[start]
    idx = 2
    while f"{tr_base} {idx}" in used:
        idx += 1
    tr_lbl, en_lbl = f"{tr_base} {idx}", f"{en_base} {idx}"
    used.add(tr_lbl)
    return tr_lbl, en_lbl


class IdPool:
    def __init__(self) -> None:
        self.used: set[str] = set()

    def make(self, parent_id: str | None, label: str, max_seg: int = 10) -> str:
        seg = slugify(label, max_seg)
        base = seg if parent_id is None else f"{parent_id}_{seg}"
        cand = base
        idx = 2
        while cand in self.used:
            cand = f"{base}_{idx}"
            idx += 1
        self.used.add(cand)
        return cand


def parse_district(slug: str, max_mah: int, max_str: int, max_plc: int):
    path = RAW_DIR / f"{slug}.json"
    if not path.exists():
        raise SystemExit(f"[HATA] Eksik ham dosya: {path}. Once fetch_osm.py calistir.")
    elements = json.loads(path.read_text(encoding="utf-8")).get("elements", [])

    mahalles: dict[str, tuple[str, float, float]] = {}
    street_grid: dict[tuple[int, int], list[tuple[float, float, str, str]]] = defaultdict(list)
    street_display: dict[str, str] = {}
    raw_places: list[tuple[dict, str, float, float]] = []
    skipped_sensitive = 0

    for el in elements:
        tags = el.get("tags") or {}
        name = clean_text(str(tags.get("name", "")))
        coords = get_coords(el)
        if not name or not coords:
            continue
        lat, lon = coords

        if tags.get("admin_level") == "8" or tags.get("place") in {"neighbourhood", "suburb", "quarter"}:
            mk = norm_mahalle_key(name)
            if mk and (mk not in mahalles or tags.get("admin_level") == "8"):
                mahalles[mk] = (normalize_mahalle_display(name), lat, lon)
            continue

        if "highway" in tags and not any(k in tags for k in ("building", "amenity", "shop", "leisure")):
            sk = norm_street_key(name)
            if sk and len(sk) >= 3:
                street_display.setdefault(sk, name)
                cell = (int(lat / CELL_DEG), int(lon / CELL_DEG))
                street_grid[cell].append((lat, lon, sk, name))
            continue

        if any(k in tags for k in ("building", "amenity", "shop", "leisure")) and is_valid_place_name(name):
            if is_sensitive_place(tags, name):
                skipped_sensitive += 1
                continue
            raw_places.append((tags, name, lat, lon))

    if not mahalles:
        raise SystemExit(f"[HATA] {slug} icinde hic mahalle bulunamadi.")

    def nearest_mahalle(lat: float, lon: float) -> str:
        return min(mahalles.items(), key=lambda kv: dist_m(lat, lon, kv[1][1], kv[1][2]))[0]

    def nearest_street(lat: float, lon: float) -> tuple[str, str] | None:
        cy, cx = int(lat / CELL_DEG), int(lon / CELL_DEG)
        best: tuple[float, str, str] | None = None
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                for slat, slon, sk, sname in street_grid.get((cy + dy, cx + dx), ()):
                    d = dist_m(lat, lon, slat, slon)
                    if d <= MAX_STREET_DIST_M and (best is None or d < best[0]):
                        best = (d, sk, street_display.get(sk, sname))
        return (best[1], best[2]) if best else None

    tree: dict[str, dict[str, dict[str, tuple[str, str, int]]]] = defaultdict(
        lambda: defaultdict(dict)
    )
    for tags, name, lat, lon in raw_places:
        addr_m = clean_text(str(tags.get("addr:suburb") or tags.get("addr:neighbourhood") or ""))
        mk = norm_mahalle_key(addr_m) if addr_m else ""
        if mk not in mahalles:
            mk = nearest_mahalle(lat, lon)

        addr_s = clean_text(str(tags.get("addr:street") or ""))
        st: tuple[str, str] | None = None
        if len(addr_s) >= 4:
            sk = norm_street_key(addr_s)
            if sk:
                st = (sk, street_display.get(sk, addr_s))
        if st is None:
            st = nearest_street(lat, lon)
        if st is None:
            continue

        sk, sdisp = st
        street_display.setdefault(sk, sdisp)
        pk = tr_lower(name)
        subtype, kind, prio = classify_place(tags, name)
        cur = tree[mk][sk].get(pk)
        if cur is None or prio > cur[2]:
            tree[mk][sk][pk] = (subtype, kind, prio)

    mah_scored = sorted(
        tree.items(),
        key=lambda kv: sum(len(pl) for pl in kv[1].values()),
        reverse=True,
    )[:max_mah]

    result = []
    for mk, streets_map in mah_scored:
        st_scored = sorted(streets_map.items(), key=lambda kv: len(kv[1]), reverse=True)[:max_str]
        streets_out = []
        for sk, places_map in st_scored:
            pl_sorted = sorted(places_map.items(), key=lambda item: (-item[1][2], item[0]))[:max_plc]
            used_labels: set[str] = set()
            chosen_places = []
            for pk, (subtype, kind, _) in pl_sorted:
                tr_lbl, en_lbl = pick_label(subtype, used_labels, f"{slug}|{mk}|{sk}|{pk}")
                chosen_places.append((tr_lbl, en_lbl, kind))
            if chosen_places:
                streets_out.append((street_display[sk], chosen_places))
        if streets_out:
            result.append((mahalles[mk][0], streets_out))
    return result, skipped_sensitive


def validate_map(nodes: list[dict], max_depth: int, tr: dict[str, str], en: dict[str, str]) -> None:
    by_id: dict[str, tuple[str | None, int, bool]] = {}
    children: dict[str, list[str]] = defaultdict(list)

    for n in nodes:
        nid = n["id"]
        if nid in by_id:
            raise SystemExit(f"[HATA] Tekrarlayan ID: {nid}")
        pid = n["parentId"]
        depth = n["depth"]
        leaf = bool(n.get("leaf", False))
        by_id[nid] = (pid, depth, leaf)
        if pid is not None:
            children[pid].append(nid)

    for nid, (pid, depth, leaf) in by_id.items():
        visited = {nid}
        cur = pid
        calc = 0
        while cur is not None:
            if cur in visited:
                raise SystemExit(f"[HATA] Dongu tespit edildi: {nid}")
            visited.add(cur)
            if cur not in by_id:
                raise SystemExit(f"[HATA] Eksik parentId: {cur}")
            calc += 1
            cur = by_id[cur][0]
        if calc != depth:
            raise SystemExit(f"[HATA] Derinlik uyusmazligi: {nid} (beklenen {calc}, yazilan {depth})")
        if leaf and depth != max_depth:
            raise SystemExit(f"[HATA] Yaprak dugum maxDepth degil: {nid}")
        if depth == max_depth - 1 and len(children[nid]) < 2:
            raise SystemExit(f"[HATA] VeryHot icin en az 2 kardes yaprak gerek: {nid}")
        if depth > 0 and (nid not in tr or nid not in en):
            raise SystemExit(f"[HATA] Sozlukte eksik anahtar: {nid}")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--max-mahalle", type=int, default=4)
    parser.add_argument("--max-streets", type=int, default=4)
    parser.add_argument("--max-places", type=int, default=5)
    args = parser.parse_args()

    nodes: list[dict] = []
    tr_dict: dict[str, str] = {"samsun_root": "Samsun"}
    en_dict: dict[str, str] = {"samsun_root": "Samsun"}
    ids = IdPool()
    kind_counts: Counter[str] = Counter()
    total_skipped = 0
    samples: list[str] = []

    def add_node(parent_id: str | None, depth: int, tr_name: str, en_name: str, leaf: bool = False, fixed_id: str | None = None) -> str:
        if fixed_id:
            ids.used.add(fixed_id)
            nid = fixed_id
        else:
            nid = ids.make(parent_id, tr_name, max_seg=8)
        entry = {"id": nid, "parentId": parent_id, "depth": depth}
        if leaf:
            entry["leaf"] = True
        nodes.append(entry)
        tr_dict[nid] = tr_name
        en_dict[nid] = en_name
        return nid

    root_id = add_node(None, 0, "Samsun", "Samsun", fixed_id="samsun_root")

    for slug, dist_name in DISTRICTS:
        dist_data, skipped = parse_district(slug, args.max_mahalle, args.max_streets, args.max_places)
        total_skipped += skipped
        dist_id = add_node(root_id, 1, dist_name, dist_name, fixed_id=f"sam_{slug}")
        for mah_name, streets in dist_data:
            mah_id = add_node(dist_id, 2, mah_name, mah_name)
            for st_name, places in streets:
                st_id = add_node(mah_id, 3, st_name, st_name)
                for pl_tr, pl_en, kind in places:
                    kind_counts[kind] += 1
                    pl_id = add_node(st_id, 4, pl_tr, pl_en)
                    if len(samples) < 5:
                        samples.append(f"{dist_name} > {mah_name} > {st_name} > {pl_tr}")
                    for sec_code, sec_tr, sec_en, rooms in TEMPLATES[kind]:
                        sec_id = add_node(pl_id, 5, sec_tr, sec_en, fixed_id=f"{pl_id}_{sec_code}")
                        for rm_code, rm_tr, rm_en, targets in rooms:
                            rm_id = add_node(sec_id, 6, rm_tr, rm_en, fixed_id=f"{sec_id}_{rm_code}")
                            for tg_code, tg_tr, tg_en in targets:
                                add_node(rm_id, 7, tg_tr, tg_en, leaf=True, fixed_id=f"{rm_id}_{tg_code}")

    validate_map(nodes, 7, tr_dict, en_dict)

    MAP_OUT.parent.mkdir(parents=True, exist_ok=True)
    TR_OUT.parent.mkdir(parents=True, exist_ok=True)
    MAP_OUT.write_text(
        json.dumps({"packId": "samsun", "difficulty": "ExtraHard", "maxDepth": 7, "nodes": nodes}, ensure_ascii=False, indent=2),
        encoding="utf-8",
    )
    TR_OUT.write_text(json.dumps(tr_dict, ensure_ascii=False, indent=2), encoding="utf-8")
    EN_OUT.write_text(json.dumps(en_dict, ensure_ascii=False, indent=2), encoding="utf-8")

    counts = Counter(n["depth"] for n in nodes)
    print(f"[OK] Toplam={len(nodes)} dugum, Yaprak={counts[7]}, ElenenHassas={total_skipped}, Turler={dict(kind_counts)}")
    for s in samples:
        print(f"[ORNEK] {s}")


if __name__ == "__main__":
    main()
