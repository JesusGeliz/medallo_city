#!/usr/bin/env python3
"""Paso 4 del pipeline: ensancha un edificio y corre todo lo que queda a su lado.

Lee data/osm/overrides/<zona>.ensanche.json y lo aplica a los mapas que ya escribieron
transform_osm.py (<zona>.map.json) y merge_catastro.py (<zona>.catastro.map.json), en
game/MedalloCity/Assets/Map/. Corre SIEMPRE al final:

    python tools/osm-pipeline/transform_osm.py
    python tools/osm-pipeline/merge_catastro.py        (opcional, si hay catastro)
    python tools/osm-pipeline/ensanchar_mapa.py

Que hace (ejemplo: el Edificio Coltejer, que en los datos sale mas angosto que en la vida real):
  1. Toma una via de referencia (calle 52) y, junto al edificio, su direccion. "Hacia la derecha" es esa direccion
     (o su contraria, segun 'hacia').
  2. Traza una linea de corte que atraviesa el edificio, perpendicular a esa direccion, a 'corte_desde_borde_m' metros de
     su borde derecho.
  3. Todo lo que queda al lado derecho del corte se corre 'ancho_m' metros hacia la derecha:
       - los edificios de la lista 'edificios_a_estirar_ids' se estiran (solo se corren sus vertices de la derecha);
       - los demas edificios y los parques se corren enteros si su centro queda a la derecha del corte;
       - las calles y el tranvia se corren punto por punto (una calle que atraviesa el corte se alarga; la seccion
         de la calle, su ancho y sus aceras no cambian).
Lo que queda a la izquierda del corte no se toca.

El corrimiento se hace una sola vez por archivo: el mapa trae la marca "ensanche_aplicado". Si vuelves a correr este
script sobre un mapa ya marcado, lo salta. Para rehacer, corre otra vez transform_osm.py (y merge_catastro.py).

Solo libreria estandar de Python 3.8 o mas nueva.
"""

import argparse
import json
import math
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
MAP_FOLDER = REPO_ROOT / "game" / "MedalloCity" / "Assets" / "Map"
OVERRIDES_FOLDER = REPO_ROOT / "data" / "osm" / "overrides"
MARK = "ensanche_aplicado"


def pairs(flat):
    return [(flat[i], flat[i + 1]) for i in range(0, len(flat), 2)]


def unpairs(points):
    return [round(c, 2) for p in points for c in p]


def centroid(points):
    return (sum(p[0] for p in points) / len(points), sum(p[1] for p in points) / len(points))


def distance_to_segment(p, a, b):
    abx, abz = b[0] - a[0], b[1] - a[1]
    length2 = abx * abx + abz * abz
    t = 0.0 if length2 == 0 else max(0.0, min(1.0, ((p[0] - a[0]) * abx + (p[1] - a[1]) * abz) / length2))
    return math.hypot(p[0] - (a[0] + t * abx), p[1] - (a[1] + t * abz))


def find_direction(map_data, way_id, near, toward):
    """Direccion unitaria de la via 'way_id' en su segmento mas cercano a 'near'. 'toward': sentido de la via o el contrario."""
    best = None
    for street in map_data["calles"]:
        if street["id"] != way_id:
            continue
        pts = pairs(street["puntos"])
        for a, b in zip(pts, pts[1:]):
            d = distance_to_segment(near, a, b)
            if best is None or d < best[0]:
                best = (d, a, b)
    if best is None:
        return None
    _, a, b = best
    length = math.hypot(b[0] - a[0], b[1] - a[1])
    dx, dz = (b[0] - a[0]) / length, (b[1] - a[1]) / length
    if toward == "contra_el_sentido_de_la_via":
        dx, dz = -dx, -dz
    return dx, dz


def apply_one(rule, map_data, label):
    buildings = {}
    for b in map_data["edificios"]:
        buildings.setdefault(b["id"], []).append(b)

    ref_id = rule["edificio_de_referencia_id"]
    if ref_id not in buildings:
        print("  {}: no esta el edificio de referencia {}; no se aplica '{}'.".format(label, ref_id, rule["nombre"]))
        return False
    ref_pts = pairs(buildings[ref_id][0]["anillo"])
    ref_center = centroid(ref_pts)
    direction = find_direction(map_data, rule["via_de_referencia_osm_id"], ref_center, rule["hacia"])
    if direction is None:
        print("  {}: no esta la via de referencia {}; no se aplica '{}'.".format(
            label, rule["via_de_referencia_osm_id"], rule["nombre"]))
        return False

    dx, dz = direction
    width = float(rule["ancho_m"])

    def u_of(p):
        return p[0] * dx + p[1] * dz

    cut = max(u_of(p) for p in ref_pts) - float(rule["corte_desde_borde_m"])
    shift = (dx * width, dz * width)

    def moved(p):
        return (p[0] + shift[0], p[1] + shift[1])

    # Cada edificio a estirar necesita vertices a los dos lados del corte; si no, el corte esta mal puesto.
    stretch_ids = set(rule["edificios_a_estirar_ids"])
    counts = {"estirados": 0, "edificios_corridos": 0, "parques": 0, "calles_corridas": 0, "calles_estiradas": 0,
              "tranvia": 0}
    warnings = []

    for b in map_data["edificios"]:
        pts = pairs(b["anillo"])
        if b["id"] in stretch_ids:
            right = [u_of(p) > cut for p in pts]
            if all(right) or not any(right):
                warnings.append("el edificio {} no queda cortado por la linea de corte; no se estira".format(b["id"]))
                continue
            b["anillo"] = unpairs([moved(p) if r else p for p, r in zip(pts, right)])
            counts["estirados"] += 1
        elif u_of(centroid(pts)) > cut:
            b["anillo"] = unpairs([moved(p) for p in pts])
            counts["edificios_corridos"] += 1

    for park in map_data.get("parques", []):
        pts = pairs(park["anillo"])
        if u_of(centroid(pts)) > cut:
            park["anillo"] = unpairs([moved(p) for p in pts])
            counts["parques"] += 1

    for street in map_data["calles"]:
        pts = pairs(street["puntos"])
        right = [u_of(p) > cut for p in pts]
        if not any(right):
            continue
        street["puntos"] = unpairs([moved(p) if r else p for p, r in zip(pts, right)])
        if all(right):
            counts["calles_corridas"] += 1
        else:
            counts["calles_estiradas"] += 1
            # Una calle que cruza el corte sin ir en la misma direccion se deforma: avisar si el cruce es muy torcido.
            for (a, b2), (ra, rb) in zip(zip(pts, pts[1:]), zip(right, right[1:])):
                if ra != rb:
                    sx, sz = b2[0] - a[0], b2[1] - a[1]
                    length = math.hypot(sx, sz)
                    if length > 0 and abs(sx * dx + sz * dz) / length < 0.94:
                        warnings.append("la calle {} ({}) cruza el corte en diagonal y queda deformada".format(
                            street["id"], street["nombre"] or "sin nombre"))

    for tram in map_data.get("tranvia", []):
        pts = pairs(tram["puntos"])
        right = [u_of(p) > cut for p in pts]
        if any(right):
            tram["puntos"] = unpairs([moved(p) if r else p for p, r in zip(pts, right)])
            counts["tranvia"] += 1

    print("  {}: '{}' -> corrido {} m; estirados {}, edificios corridos {}, parques {}, calles corridas {} y "
          "estiradas {}, tramos de tranvia {}.".format(label, rule["nombre"], width, counts["estirados"],
                                                      counts["edificios_corridos"], counts["parques"],
                                                      counts["calles_corridas"], counts["calles_estiradas"],
                                                      counts["tranvia"]))
    for warning in sorted(set(warnings)):
        print("    AVISO: {}".format(warning))
    return True


def main():
    parser = argparse.ArgumentParser(description="Ensancha un edificio y corre lo que queda a su lado.")
    parser.add_argument("--name", default="coltejer", help="nombre de la zona")
    parser.add_argument("--map-folder", default=str(MAP_FOLDER), help="carpeta de los mapas (por defecto Assets/Map)")
    args = parser.parse_args()

    rules_path = OVERRIDES_FOLDER / "{}.ensanche.json".format(args.name)
    if not rules_path.exists():
        print("No hay {}: no hay nada que ensanchar.".format(rules_path.name))
        return 0
    rules = json.loads(rules_path.read_text(encoding="utf-8"))["ensanches"]

    folder = Path(args.map_folder)
    targets = [folder / "{}.map.json".format(args.name), folder / "{}.catastro.map.json".format(args.name)]
    existing = [path for path in targets if path.exists()]
    if not existing:
        print("Falta {}. Corre primero transform_osm.py.".format(targets[0]))
        return 1

    for path in existing:
        map_data = json.loads(path.read_text(encoding="utf-8"))
        if map_data.get(MARK):
            print("{}: ya tiene el ensanche aplicado; se salta. (Para rehacerlo, corre otra vez transform_osm.py"
                  " y merge_catastro.py.)".format(path.name))
            continue
        applied = [rule["nombre"] for rule in rules if apply_one(rule, map_data, path.name)]
        if not applied:
            print("{}: no se pudo aplicar ningun ensanche; no se escribe nada.".format(path.name))
            continue
        map_data[MARK] = applied
        path.write_text(json.dumps(map_data, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
        print("Escrito: {}".format(path.name))
    return 0


if __name__ == "__main__":
    sys.exit(main())
