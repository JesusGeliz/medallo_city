#!/usr/bin/env python3
"""Paso 2b del pipeline: mezcla el catastro de Medellin con el mapa de OpenStreetMap.

Entrada:
    game/MedalloCity/Assets/Map/<zona>.map.json      (hecho por transform_osm.py, solo OpenStreetMap)
    data/catastro/raw/<zona>.catastro.json           (hecho por download_catastro.py)
Salida:
    game/MedalloCity/Assets/Map/<zona>.catastro.map.json   (mismo formato, edificios mezclados)

Que hace con los edificios (calles, tranvia y parques pasan sin cambios):
  1. Los poligonos del catastro pasan a ser los edificios: traen el numero de pisos real de casi todos.
     Altura = pisos x 3,5 m (altura_origen = "catastro"; 3,5 m por piso es una estimacion, no una medida).
  2. Un edificio de OpenStreetMap cubierto en mas de la mitad por poligonos del catastro se descarta
     (seria el mismo edificio dos veces). Los que el catastro no cubre se conservan.
  3. De OpenStreetMap se aprovechan los NOMBRES (se le pone el nombre al poligono del catastro que
     mas se le superpone) y las alturas conocidas puestas a mano (el Coltejer: 175 m).
  4. Poligonos casi identicos (mismo centro y area) se reducen al de mas pisos; poligonos de menos
     de 4 m2 se descartan; los contornos se simplifican a 0,25 m. Los patios interiores (huecos)
     NO se respetan: el edificio queda macizo.

IMPORTANTE (licencia): la licencia de la capa del catastro NO esta verificada. Por eso el archivo de
salida (*.catastro.map.json) esta en .gitignore y NO debe subirse al repositorio. El mapa de solo
OpenStreetMap (<zona>.map.json) sigue siendo el unico apto para subir.

Uso (desde la raiz del repositorio):
    python tools/osm-pipeline/merge_catastro.py
    python tools/osm-pipeline/merge_catastro.py --name coltejer

Solo libreria estandar de Python 3.8 o mas nueva.
"""

import argparse
import json
import math
import sys
from pathlib import Path

METERS_PER_DEGREE_LAT = 111_320.0
METERS_PER_LEVEL = 3.5
SIMPLIFY_TOLERANCE_M = 0.25
MIN_AREA_M2 = 4.0
SAMPLE_STEP_M = 3.0
OSM_COVERED_FRACTION = 0.5   # un edificio de OSM cubierto por el catastro en esta fraccion o mas se descarta
MISMATCH_RATIO = 1.3         # aviso si las alturas de OSM y catastro difieren mas que esto
ESTIMATED_MIN_HEIGHT = 9.0   # igual que transform_osm.py
ESTIMATED_MAX_HEIGHT = 18.0

REPO_ROOT = Path(__file__).resolve().parents[2]
CATASTRO_FOLDER = REPO_ROOT / "data" / "catastro" / "raw"
MAP_FOLDER = REPO_ROOT / "game" / "MedalloCity" / "Assets" / "Map"


# --- geometria -------------------------------------------------------------------------------

def signed_area(ring):
    return 0.5 * sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(ring, ring[1:] + ring[:1]))


def centroid(ring):
    return (sum(p[0] for p in ring) / len(ring), sum(p[1] for p in ring) / len(ring))


def bounds(ring):
    xs = [p[0] for p in ring]
    zs = [p[1] for p in ring]
    return (min(xs), min(zs), max(xs), max(zs))


def point_in_ring(point, ring):
    x, z = point
    inside = False
    j = len(ring) - 1
    for i in range(len(ring)):
        xi, zi = ring[i]
        xj, zj = ring[j]
        if (zi > z) != (zj > z) and x < (xj - xi) * (z - zi) / (zj - zi) + xi:
            inside = not inside
        j = i
    return inside


def distance_to_line(point, a, b):
    ax, az = a
    bx, bz = b
    dx, dz = bx - ax, bz - az
    length_sq = dx * dx + dz * dz
    if length_sq == 0:
        return math.hypot(point[0] - ax, point[1] - az)
    t = max(0.0, min(1.0, ((point[0] - ax) * dx + (point[1] - az) * dz) / length_sq))
    return math.hypot(point[0] - (ax + t * dx), point[1] - (az + t * dz))


def simplify_ring(ring, tolerance):
    """Douglas-Peucker sobre un anillo cerrado; si quedan menos de 3 puntos devuelve el original."""
    path = ring + [ring[0]]
    keep = [False] * len(path)
    keep[0] = keep[-1] = True
    stack = [(0, len(path) - 1)]
    while stack:
        start, end = stack.pop()
        farthest, index = 0.0, None
        for i in range(start + 1, end):
            d = distance_to_line(path[i], path[start], path[end])
            if d > farthest:
                farthest, index = d, i
        if index is not None and farthest > tolerance:
            keep[index] = True
            stack.append((start, index))
            stack.append((index, end))
    simplified = [p for p, k in zip(path[:-1], keep[:-1]) if k]
    return simplified if len(simplified) >= 3 else ring


def clean_ring(points):
    """Quita el cierre repetido y puntos duplicados; deja el anillo antihorario; None si no sirve."""
    ring = []
    for p in points:
        if not ring or (abs(p[0] - ring[-1][0]) > 1e-6 or abs(p[1] - ring[-1][1]) > 1e-6):
            ring.append(p)
    if len(ring) > 1 and abs(ring[0][0] - ring[-1][0]) < 1e-6 and abs(ring[0][1] - ring[-1][1]) < 1e-6:
        ring.pop()
    if len(ring) < 3:
        return None
    ring = simplify_ring(ring, SIMPLIFY_TOLERANCE_M)
    if signed_area(ring) < 0:
        ring.reverse()
    return ring if abs(signed_area(ring)) >= MIN_AREA_M2 else None


def flat(ring):
    return [round(c, 2) for p in ring for c in p]


def unflat(values):
    return [(values[i], values[i + 1]) for i in range(0, len(values) - 1, 2)]


def estimated_height(osm_id):
    span = ESTIMATED_MAX_HEIGHT - ESTIMATED_MIN_HEIGHT
    return round(ESTIMATED_MIN_HEIGHT + (osm_id * 2654435761 % 1000) / 1000.0 * span, 1)


# --- carga del catastro ----------------------------------------------------------------------

def make_projector(lat0, lon0):
    lon_factor = METERS_PER_DEGREE_LAT * math.cos(math.radians(lat0))
    return lambda lon, lat: ((lon - lon0) * lon_factor, (lat - lat0) * METERS_PER_DEGREE_LAT)


def load_catastro(path, project, limit):
    """Devuelve (lista de construcciones, estadisticas). Cada una: id, pisos, anillo, area, centro, caja."""
    collection = json.loads(path.read_text(encoding="utf-8"))
    stats = {"leidos": 0, "multipoligonos": 0, "con_huecos": 0, "sin_geometria_valida": 0,
             "fuera_de_la_zona": 0, "repetidos": 0}
    candidates = []

    for index, feature in enumerate(collection.get("features", [])):
        stats["leidos"] += 1
        geometry = feature.get("geometry") or {}
        properties = feature.get("properties") or {}
        if geometry.get("type") == "Polygon":
            polygons = [geometry["coordinates"]]
        elif geometry.get("type") == "MultiPolygon":
            polygons = geometry["coordinates"]
            stats["multipoligonos"] += 1
        else:
            stats["sin_geometria_valida"] += 1
            continue

        pisos = properties.get("numero_pisos")
        pisos = float(pisos) if pisos not in (None, "") and float(pisos) > 0 else None
        base_id = properties.get("objectid") or feature.get("id") or (10_000_000 + index)

        for part, rings in enumerate(polygons):
            if not rings:
                continue
            if len(rings) > 1:
                stats["con_huecos"] += 1
            ring = clean_ring([project(lon, lat) for lon, lat in rings[0]])
            if ring is None:
                stats["sin_geometria_valida"] += 1
                continue
            cx, cz = centroid(ring)
            if abs(cx) > limit or abs(cz) > limit:
                stats["fuera_de_la_zona"] += 1
                continue
            candidates.append({
                "id": int(base_id) * 10 + part, "pisos": pisos, "anillo": ring,
                "area": abs(signed_area(ring)), "centro": (cx, cz), "caja": bounds(ring),
                "nombre": "", "tipo": "catastro", "altura": None, "origen": None,
            })

    best = {}
    for item in candidates:
        key = (round(item["centro"][0]), round(item["centro"][1]), round(item["area"]))
        current = best.get(key)
        if current is None:
            best[key] = item
        else:
            stats["repetidos"] += 1
            if (item["pisos"] or -1) > (current["pisos"] or -1):
                best[key] = item
    return list(best.values()), stats


# --- mezcla ----------------------------------------------------------------------------------

def sample_points(ring, step):
    """Puntos en rejilla dentro del anillo; si no cae ninguno (edificio chico), usa el centro."""
    x0, z0, x1, z1 = bounds(ring)
    points = []
    x = x0 + step / 2
    while x < x1:
        z = z0 + step / 2
        while z < z1:
            if point_in_ring((x, z), ring):
                points.append((x, z))
            z += step
        x += step
    return points or [centroid(ring)]


def covering_buildings(point, catastro):
    return [c for c in catastro
            if c["caja"][0] <= point[0] <= c["caja"][2] and c["caja"][1] <= point[1] <= c["caja"][3]
            and point_in_ring(point, c["anillo"])]


def analyse_osm_building(osm, catastro):
    """Devuelve (fraccion cubierta por el catastro, {indice del catastro: muestras})."""
    samples = sample_points(osm["_anillo"], SAMPLE_STEP_M)
    covered, hits = 0, {}
    for sample in samples:
        found = covering_buildings(sample, catastro)
        if found:
            covered += 1
            for item in found:
                hits[id(item)] = hits.get(id(item), 0) + 1
    return covered / len(samples), hits


def main():
    parser = argparse.ArgumentParser(description="Mezcla el catastro de Medellin con el mapa de OpenStreetMap.")
    parser.add_argument("--name", default="coltejer", help="nombre de la zona")
    args = parser.parse_args()

    osm_path = MAP_FOLDER / "{}.map.json".format(args.name)
    catastro_path = CATASTRO_FOLDER / "{}.catastro.json".format(args.name)
    if not osm_path.exists():
        print("Falta {}. Corre primero transform_osm.py.".format(osm_path))
        return 1
    if not catastro_path.exists():
        print("Falta {}. Corre primero download_catastro.py.".format(catastro_path))
        return 1

    base = json.loads(osm_path.read_text(encoding="utf-8"))
    if base.get("ensanche_aplicado"):
        print("{} ya trae el ensanche aplicado (ensanchar_mapa.py): mezclarlo con el catastro sin corregir dejaria "
              "los edificios corridos a medias. Corre primero transform_osm.py y despues este script.".format(
                  osm_path.name))
        return 1
    limit = base["medio_lado_m"] + 10.0
    project = make_projector(base["origen"]["lat"], base["origen"]["lon"])

    catastro, stats = load_catastro(catastro_path, project, limit)
    print("Catastro: {} construcciones leidas -> {} utiles".format(stats["leidos"], len(catastro)))
    print("  descartadas: {} repetidas, {} sin geometria valida o menores de {:.0f} m2, {} fuera de la zona".format(
        stats["repetidos"], stats["sin_geometria_valida"], MIN_AREA_M2, stats["fuera_de_la_zona"]))
    if stats["con_huecos"]:
        print("  AVISO: {} tienen patios interiores (huecos): quedan macizos".format(stats["con_huecos"]))
    if not catastro:
        print("Error: no quedo ninguna construccion. No se escribe nada.")
        return 1

    osm_buildings = base["edificios"]
    for osm in osm_buildings:
        osm["_anillo"] = unflat(osm["anillo"])

    kept, replaced, diagnostics = [], 0, []
    claimed_names = set()
    landmarks = []
    for osm in osm_buildings:
        fraction, hits = analyse_osm_building(osm, catastro)
        by_id = {id(c): c for c in catastro}
        ranked = sorted(hits.items(), key=lambda kv: -kv[1])
        is_landmark = osm["altura_origen"] == "conocida"

        if ranked and osm["nombre"]:
            winner = by_id[ranked[0][0]]
            if id(winner) not in claimed_names:
                winner["nombre"] = osm["nombre"]
                if osm["tipo"] != "yes":
                    winner["tipo"] = osm["tipo"]
                claimed_names.add(id(winner))
            diagnostics.append((osm, winner))
        if is_landmark and ranked:
            tallest = max((by_id[k] for k in hits), key=lambda c: c["pisos"] or 0)
            tallest["altura"], tallest["origen"] = osm["altura"], "conocida"
            landmarks.append((osm, tallest))

        if fraction >= OSM_COVERED_FRACTION and ranked:
            replaced += 1
        else:
            kept.append(osm)

    merged = []
    for item in catastro:
        if item["origen"] is None:
            if item["pisos"]:
                item["altura"], item["origen"] = round(item["pisos"] * METERS_PER_LEVEL, 1), "catastro"
            else:
                item["altura"], item["origen"] = estimated_height(item["id"]), "estimada"
        merged.append({
            "id": item["id"], "nombre": item["nombre"], "tipo": item["tipo"],
            "altura": item["altura"], "altura_origen": item["origen"], "anillo": flat(item["anillo"]),
        })
    for osm in kept:
        merged.append({key: value for key, value in osm.items() if not key.startswith("_")})

    origins = {}
    for building in merged:
        origins[building["altura_origen"]] = origins.get(building["altura_origen"], 0) + 1
    zone_area = (2 * base["medio_lado_m"]) ** 2
    built_area = sum(abs(signed_area(unflat(b["anillo"]))) for b in merged)

    print("\nEdificios de OpenStreetMap: {} descartados (ya estan en el catastro), {} conservados".format(
        replaced, len(kept)))
    print("Edificios en el mapa mezclado: {} (antes {})".format(len(merged), len(osm_buildings)))
    print("Origen de las alturas: {}".format(origins))
    print("Cobertura de edificios: {:.0f} % de la zona (antes {:.0f} %)".format(
        100 * built_area / zone_area,
        100 * sum(abs(signed_area(o["_anillo"])) for o in osm_buildings) / zone_area))

    for osm, tallest in landmarks:
        print("Altura conocida: {} -> poligono del catastro {} ({} pisos segun catastro), altura {} m".format(
            osm["nombre"] or osm["id"], tallest["id"], int(tallest["pisos"] or 0), tallest["altura"]))

    print("\nEdificios con nombre: altura en OpenStreetMap contra catastro")
    for osm, winner in sorted(diagnostics, key=lambda pair: -(pair[1]["pisos"] or 0))[:25]:
        osm_h, cat_h = osm["altura"], winner["altura"]
        osm_real = osm["altura_origen"] != "estimada"
        flag = ""
        if osm_real and cat_h and max(osm_h, cat_h) / max(1e-6, min(osm_h, cat_h)) > MISMATCH_RATIO:
            flag = "  <-- NO CUADRAN"
        print("  {:<40s} OSM {:>6.1f} m ({:<8s}) | catastro {:>2s} pisos = {:>6.1f} m{}".format(
            (osm["nombre"] or str(osm["id"]))[:40], osm_h, osm["altura_origen"],
            str(int(winner["pisos"])) if winner["pisos"] else "?", cat_h or 0.0, flag))

    output = {key: value for key, value in base.items() if key != "edificios"}
    output["fuente"] = ("Datos (c) colaboradores de OpenStreetMap, ODbL. Construcciones y pisos: Subsecretaria de "
                        "Catastro, Alcaldia de Medellin (licencia SIN verificar: NO subir al repositorio).")
    output["con_catastro"] = True
    output["edificios"] = merged

    out_path = MAP_FOLDER / "{}.catastro.map.json".format(args.name)
    out_path.write_text(json.dumps(output, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
    print("\nEscrito: {} ({:.0f} KB)".format(out_path.relative_to(REPO_ROOT), out_path.stat().st_size / 1024))
    print("Recuerda: este archivo NO se sube al repositorio (esta en .gitignore).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
