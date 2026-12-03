#!/usr/bin/env python3
"""Paso 5 del pipeline: marca en el mapa los edificios que Unity dibuja con detalle (fachada con columnas).

Lee data/osm/overrides/<zona>.edificios.json y escribe, en cada edificio indicado de <zona>.map.json y de
<zona>.catastro.map.json (game/MedalloCity/Assets/Map/), un campo "frente":

    indice_arista   cual arista del contorno es el frente (la que mira a la via de referencia)
    retranqueo_m    cuanto se mete el frente hacia adentro entre el piso y 'alto_curva_m' (curva suave)
    alto_curva_m    altura de esa curva
    alto_madera_m   altura de la franja de madera oscura del primer piso
    columnas, columna_ancho_m, columna_fondo_m   las columnas verticales de concreto del frente

MapLoader/MapFacadeBuilder dibuja el frente a partir de ese campo. Corre al final de todo:

    python tools/osm-pipeline/transform_osm.py
    python tools/osm-pipeline/merge_catastro.py        (opcional)
    python tools/osm-pipeline/ensanchar_mapa.py
    python tools/osm-pipeline/detallar_edificios.py

Se puede repetir sin problema: el campo "frente" se vuelve a escribir igual.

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
MIN_FACING = 0.8  # que tanto debe mirar la arista a la via (1 = de frente)


def pairs(flat):
    return [(flat[i], flat[i + 1]) for i in range(0, len(flat), 2)]


def closest_point_on_way(map_data, way_id, p):
    best = None
    for street in map_data["calles"]:
        if street["id"] != way_id:
            continue
        pts = pairs(street["puntos"])
        for a, b in zip(pts, pts[1:]):
            abx, abz = b[0] - a[0], b[1] - a[1]
            length2 = abx * abx + abz * abz
            t = 0.0 if length2 == 0 else max(0.0, min(1.0, ((p[0] - a[0]) * abx + (p[1] - a[1]) * abz) / length2))
            q = (a[0] + t * abx, a[1] + t * abz)
            d = math.hypot(p[0] - q[0], p[1] - q[1])
            if best is None or d < best[0]:
                best = (d, q)
    return best


def front_edge(ring, map_data, way_id):
    """Indice de la arista mas larga cuya normal exterior mira hacia la via. El contorno va en sentido antihorario."""
    best = None
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]
        dx, dz = b[0] - a[0], b[1] - a[1]
        length = math.hypot(dx, dz)
        if length < 1.0:
            continue
        normal = (dz / length, -dx / length)  # exterior, porque el anillo es antihorario
        mid = ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2)
        found = closest_point_on_way(map_data, way_id, mid)
        if found is None:
            return None
        _, q = found
        to_street = (q[0] - mid[0], q[1] - mid[1])
        norm = math.hypot(*to_street)
        if norm == 0:
            continue
        facing = (normal[0] * to_street[0] + normal[1] * to_street[1]) / norm
        if facing >= MIN_FACING and (best is None or length > best[1]):
            best = (i, length, facing)
    return best


def main():
    parser = argparse.ArgumentParser(description="Marca el frente de los edificios con detalle.")
    parser.add_argument("--name", default="coltejer", help="nombre de la zona")
    parser.add_argument("--map-folder", default=str(MAP_FOLDER), help="carpeta de los mapas (por defecto Assets/Map)")
    args = parser.parse_args()

    rules_path = OVERRIDES_FOLDER / "{}.edificios.json".format(args.name)
    if not rules_path.exists():
        print("No hay {}: no hay nada que detallar.".format(rules_path.name))
        return 0
    rules = json.loads(rules_path.read_text(encoding="utf-8"))["edificios"]

    folder = Path(args.map_folder)
    targets = [folder / "{}.map.json".format(args.name), folder / "{}.catastro.map.json".format(args.name)]
    existing = [path for path in targets if path.exists()]
    if not existing:
        print("Falta {}. Corre primero transform_osm.py.".format(targets[0]))
        return 1

    for path in existing:
        map_data = json.loads(path.read_text(encoding="utf-8"))
        changed = 0
        for rule in rules:
            for building in map_data["edificios"]:
                if building["id"] != rule["edificio_id"]:
                    continue
                ring = pairs(building["anillo"])
                found = front_edge(ring, map_data, rule["via_de_referencia_osm_id"])
                if found is None:
                    print("  {}: el edificio {} no tiene ninguna arista que mire a la via {}; se deja sin detalle.".format(
                        path.name, building["id"], rule["via_de_referencia_osm_id"]))
                    continue
                index, length, facing = found
                building["frente"] = {
                    "indice_arista": index,
                    "retranqueo_m": float(rule["retranqueo_m"]),
                    "alto_curva_m": float(rule["alto_curva_m"]),
                    "alto_madera_m": float(rule["alto_madera_m"]),
                    "columnas": int(rule["columnas"]),
                    "columna_ancho_m": float(rule["columna_ancho_m"]),
                    "columna_fondo_m": float(rule["columna_fondo_m"]),
                }
                changed += 1
                print("  {}: edificio {} -> frente = arista {} ({:.1f} m de largo, mira a la via con {:.2f}); "
                      "{} columnas.".format(path.name, building["id"], index, length, facing, rule["columnas"]))
                if rule["columnas"] * rule["columna_ancho_m"] > length:
                    print("    AVISO: las columnas no caben en el frente ({:.1f} m); Unity lo dibuja sin detalle.".format(
                        length))
        if changed:
            path.write_text(json.dumps(map_data, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
            print("Escrito: {}".format(path.name))
        else:
            print("{}: ningun edificio cambio.".format(path.name))
    return 0


if __name__ == "__main__":
    sys.exit(main())
