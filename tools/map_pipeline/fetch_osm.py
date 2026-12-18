from __future__ import annotations

import argparse
import json
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

RAW_DIR = Path(__file__).resolve().parent / "raw"
ENDPOINTS = [
    "https://overpass-api.de/api/interpreter",
    "https://overpass.kumi.systems/api/interpreter",
]
DISTRICTS = [
    ("atakum", "Atakum"),
    ("ilkadim", "İlkadım"),
    ("canik", "Canik"),
]
QUERY_TEMPLATE = """[out:json][timeout:90];
rel["name"="Samsun"]["boundary"="administrative"]["admin_level"="4"];
map_to_area->.prov;
rel["name"="{district}"]["boundary"="administrative"]["admin_level"="6"](area.prov);
map_to_area->.dist;
(
  rel["admin_level"="8"]["name"](area.dist);
  node["place"~"^(neighbourhood|suburb|quarter)$"]["name"](area.dist);
  way["highway"~"^(primary|secondary|tertiary|residential|unclassified|living_street|pedestrian|trunk)$"]["name"](area.dist);
  nwr["name"]["building"](area.dist);
  nwr["name"]["amenity"~"^(cafe|restaurant|bar|pub|fast_food|library|university|school|hospital|pharmacy|cinema|theatre|marketplace|mall)$"](area.dist);
  nwr["name"]["shop"~"^(mall|supermarket|department_store|bakery|books)$"](area.dist);
  nwr["name"]["leisure"~"^(park|garden|stadium|sports_centre|fitness_centre)$"](area.dist);
);
out center tags;
"""


def fetch_district(slug: str, name: str, refresh: bool) -> None:
    RAW_DIR.mkdir(parents=True, exist_ok=True)
    out_file = RAW_DIR / f"{slug}.json"
    if out_file.exists() and not refresh:
        data = json.loads(out_file.read_text(encoding="utf-8"))
        print(f"[CACHE] {name}: {len(data.get('elements', []))} kayit -> {out_file.name}")
        return

    query = QUERY_TEMPLATE.format(district=name)
    payload = urllib.parse.urlencode({"data": query}).encode("utf-8")
    headers = {
        "Content-Type": "application/x-www-form-urlencoded; charset=utf-8",
        "User-Agent": "SicakSogukMapPipeline/1.0 (student-portfolio-dev)",
    }

    last_err: Exception | None = None
    for endpoint in ENDPOINTS:
        for attempt in range(1, 3):
            try:
                req = urllib.request.Request(endpoint, data=payload, headers=headers, method="POST")
                with urllib.request.urlopen(req, timeout=120) as resp:
                    body = resp.read().decode("utf-8")
                data = json.loads(body)
                elems = data.get("elements", [])
                if not elems:
                    raise RuntimeError("Overpass bos sonuc dondurdu")
                out_file.write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")
                size_kb = out_file.stat().st_size / 1024
                print(f"[INDIRILDI] {name}: {len(elems)} kayit ({size_kb:.0f} KB)")
                return
            except (urllib.error.URLError, TimeoutError, json.JSONDecodeError, RuntimeError) as exc:
                last_err = exc
                print(f"[TEKRAR] {name} ({endpoint}, deneme {attempt}): {exc}", file=sys.stderr)
                time.sleep(3 * attempt)

    raise SystemExit(f"[HATA] {name} alinamadi: {last_err}")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--refresh", action="store_true", help="Onbellek yerine yeniden indir")
    args = parser.parse_args()

    for i, (slug, name) in enumerate(DISTRICTS):
        fetch_district(slug, name, args.refresh)
        if i < len(DISTRICTS) - 1:
            time.sleep(1.5)


if __name__ == "__main__":
    main()
