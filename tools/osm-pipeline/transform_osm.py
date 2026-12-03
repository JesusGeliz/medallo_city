#!/usr/bin/env python3
"""Paso 2 del pipeline: convierte los datos crudos de OpenStreetMap en un mapa en metros.

Lee data/osm/raw/<zona>.json (+ <zona>.meta.json, que trae el centro) y escribe
game/MedalloCity/Assets/Map/<zona>.map.json, que es lo que lee Unity.

Sistema de coordenadas del archivo de salida (metros, origen = centro de la zona):
    x = hacia el este, z = hacia el norte. La altura (y) la pone Unity.
Se conserva la orientacion real de las calles (la cuadricula del centro esta girada ~60 grados).
Los puntos de calles, tranvia y los anillos de edificios y parques son listas planas
[x0, z0, x1, z1, ...] porque el lector de Unity (JsonUtility) no entiende listas de listas.
Los anillos de edificios y parques van en sentido antihorario visto desde arriba (x a la derecha, z hacia arriba).

Que es dato real y que es estimacion (cada edificio lo dice en "altura_origen"):
    "osm"        -> la etiqueta height de OpenStreetMap
    "pisos"      -> building:levels x 3.5 m (estimacion a partir de los pisos reales)
    "conocida"   -> altura puesta a mano en ALTURAS_CONOCIDAS (ver abajo)
    "estimada"   -> el edificio no trae altura ni pisos: se inventa una entre 9 y 18 m
                    (siempre la misma para el mismo edificio). NO es un dato real.

Ancho de calles: si OpenStreetMap no lo trae se estima (carriles x 3,3 m, "ancho_origen": "estimado"). Las calles
que se han revisado a ojo en el terreno estan en data/osm/overrides/<zona>.calles.json: se aplican por id de via y
quedan con "ancho_origen": "verificado_a_ojo" (sigue siendo una medida aproximada, no una medida con regla).
Si la correccion trae "piezas" (acera, bordillo, plantas, calzada...), la calle sale con "perfil" (lista de
{tipo, ancho}, desde el lado de la manzana) y "perfil_lado_inicio" ("derecha" o "izquierda"): Unity dibuja las piezas.
Si trae "desplazamiento_m", la calle sale con "perfil_desplazamiento": metros que se corre toda la seccion (calzada
incluida) respecto al eje de OpenStreetMap, hacia el lado de la ultima pieza (lejos de la primera).
Si trae "extender_hasta_fachadas_m", sale "perfil_extension_fachada": las piezas de los extremos de la seccion se estiran
hasta tocar la pared de los edificios si la pared queda a menos de esos metros. Unity ademas corta toda la seccion
contra las paredes (nada se mete dentro de un edificio) y quita las lineas de OpenStreetMap que caen dentro de la seccion.
Si trae "recortar_contra_paredes": false, sale "perfil_sin_recorte": true: las piezas conservan su ancho aunque un edificio
sobresalga (los contornos de los datos pueden estar mal) y solo se estiran hacia afuera para rellenar los huecos.

Uso (desde la raiz del repositorio):
    python tools/osm-pipeline/transform_osm.py
    python tools/osm-pipeline/transform_osm.py --name coltejer

Solo libreria estandar de Python 3.8 o mas nueva. Datos (c) colaboradores de OpenStreetMap, ODbL.
"""

import argparse
import json
import math
import sys
from pathlib import Path

METERS_PER_DEGREE_LAT = 111_320.0
METERS_PER_LEVEL = 3.5
ESTIMATED_MIN_HEIGHT = 9.0
ESTIMATED_MAX_HEIGHT = 18.0
CLIP_MARGIN_METERS = 10.0

# Alturas puestas a mano (id de OpenStreetMap -> metros). Solo con fuente.
# Edificio Coltejer: 175 m (ver docs/decisions/0002-zona-inicial.md). OpenStreetMap solo trae 38 pisos.
ALTURAS_CONOCIDAS = {
    31973359: 175.0,
}

# Ancho de calzada (metros) por tipo de via cuando OpenStreetMap no lo dice. Son estimaciones.
LANE_WIDTH = 3.3
DEFAULT_LANES = {
    "primary": 3, "secondary": 2, "tertiary": 2, "residential": 2, "unclassified": 2,
    "secondary_link": 1, "busway": 1,
}
FIXED_WIDTH = {"service": 4.0, "footway": 2.0, "pedestrian": 6.0, "cycleway": 2.0, "steps": 2.0, "path": 2.0}
SKIPPED_HIGHWAYS = {"platform", "elevator"}

REPO_ROOT = Path(__file__).resolve().parents[2]
RAW_FOLDER = REPO_ROOT / "data" / "osm" / "raw"
OUT_FOLDER = REPO_ROOT / "game" / "MedalloCity" / "Assets" / "Map"
OVERRIDES_FOLDER = REPO_ROOT / "data" / "osm" / "overrides"


def make_projector(lat0, lon0):
    lon_factor = METERS_PER_DEGREE_LAT * math.cos(math.radians(lat0))

    def project(point):
        return (round((point["lon"] - lon0) * lon_factor, 2),
                round((point["lat"] - lat0) * METERS_PER_DEGREE_LAT, 2))

    return project


def parse_number(text):
    """Lee '12', '12.5', '12 m' o '12,5'; devuelve None si no es un numero."""
    if text is None:
        return None
    cleaned = str(text).lower().replace("m", "").replace(",", ".").strip()
    try:
        value = float(cleaned)
    except ValueError:
        return None
    return value if value > 0 else None


def clip_segment(a, b, limit):
    """Recorta el segmento a-b al cuadrado [-limit, limit]; devuelve None si queda fuera."""
    t0, t1 = 0.0, 1.0
    dx, dz = b[0] - a[0], b[1] - a[1]
    for p, q in ((-dx, a[0] + limit), (dx, limit - a[0]), (-dz, a[1] + limit), (dz, limit - a[1])):
        if p == 0:
            if q < 0:
                return None
        else:
            r = q / p
            if p < 0:
                if r > t1:
                    return None
                t0 = max(t0, r)
            else:
                if r < t0:
                    return None
                t1 = min(t1, r)
    return ((round(a[0] + t0 * dx, 2), round(a[1] + t0 * dz, 2)),
            (round(a[0] + t1 * dx, 2), round(a[1] + t1 * dz, 2)))


def clip_polyline(points, limit):
    """Recorta una polilinea; puede devolver varios trozos si sale y vuelve a entrar."""
    pieces, current = [], []
    for a, b in zip(points, points[1:]):
        clipped = clip_segment(a, b, limit)
        if clipped is None:
            if len(current) >= 2:
                pieces.append(current)
            current = []
            continue
        start, end = clipped
        if current and current[-1] == start:
            current.append(end)
        else:
            if len(current) >= 2:
                pieces.append(current)
            current = [start, end]
    if len(current) >= 2:
        pieces.append(current)
    return pieces


def flat(points):
    """[(x, z), ...] -> [x0, z0, x1, z1, ...] (Unity lee listas planas, no listas de listas)."""
    return [round(c, 2) for p in points for c in p]


def signed_area(ring):
    return 0.5 * sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(ring, ring[1:] + ring[:1]))


def clean_ring(points):
    """Quita el punto de cierre repetido y deja el anillo en sentido antihorario."""
    ring = list(points)
    if len(ring) > 1 and ring[0] == ring[-1]:
        ring = ring[:-1]
    if len(ring) < 3:
        return None
    if signed_area(ring) < 0:
        ring.reverse()
    return ring if abs(signed_area(ring)) > 1.0 else None


def centroid(ring):
    return (sum(p[0] for p in ring) / len(ring), sum(p[1] for p in ring) / len(ring))


def estimated_height(osm_id):
    """Altura inventada pero estable: siempre la misma para el mismo edificio."""
    span = ESTIMATED_MAX_HEIGHT - ESTIMATED_MIN_HEIGHT
    return round(ESTIMATED_MIN_HEIGHT + (osm_id * 2654435761 % 1000) / 1000.0 * span, 1)


def building_height(element):
    """Devuelve (altura en metros, origen, aviso o None)."""
    tags = element["tags"]
    osm_id = element["id"]
    levels = parse_number(tags.get("building:levels"))
    tagged = parse_number(tags.get("height"))
    if osm_id in ALTURAS_CONOCIDAS:
        return ALTURAS_CONOCIDAS[osm_id], "conocida", None
    if tagged is not None:
        if levels is not None and tagged > levels * METERS_PER_LEVEL * 1.6:
            warning = "height={} m no cuadra con {} pisos; se uso {} pisos".format(
                tagged, int(levels), int(levels))
            return round(levels * METERS_PER_LEVEL, 1), "pisos", warning
        return tagged, "osm", None
    if levels is not None:
        return round(levels * METERS_PER_LEVEL, 1), "pisos", None
    return estimated_height(osm_id), "estimada", None


def road_width(tags):
    highway = tags["highway"]
    explicit = parse_number(tags.get("width"))
    if explicit is not None:
        return explicit, "osm"
    if highway in FIXED_WIDTH:
        return FIXED_WIDTH[highway], "estimado"
    lanes = parse_number(tags.get("lanes")) or DEFAULT_LANES.get(highway, 2)
    return round(lanes * LANE_WIDTH, 1), "estimado"


def outer_rings(element, project):
    """Anillos cerrados exteriores de una relacion tipo multipoligono."""
    rings = []
    for member in element.get("members", []):
        geometry = member.get("geometry")
        if member.get("role") == "outer" and geometry:
            ring = clean_ring([project(p) for p in geometry]) if geometry[0] == geometry[-1] else None
            if ring:
                rings.append(ring)
    return rings


def load_street_overrides(zone):
    """Lee data/osm/overrides/<zona>.calles.json. Devuelve ({id de via: correccion}, lista de problemas)."""
    path = OVERRIDES_FOLDER / "{}.calles.json".format(zone)
    if not path.exists():
        return {}, []
    overrides, problems = {}, []
    for entry in json.loads(path.read_text(encoding="utf-8")).get("calles", []):
        name = entry.get("nombre", "?")
        pieces = entry.get("piezas", [])
        declared = entry.get("ancho_total_m")
        if pieces and declared is not None:
            total = round(sum(piece["ancho_m"] for piece in pieces), 2)
            if abs(total - declared) > 0.01:
                problems.append("{}: ancho_total_m dice {} pero las piezas suman {}".format(name, declared, total))
        if float(entry["ancho_en_mapa_m"]) <= 0:
            problems.append("{}: ancho_en_mapa_m debe ser mayor que 0".format(name))
            continue
        for way_id in entry["osm_way_ids"]:
            overrides[int(way_id)] = entry
    return overrides, problems


def main():
    parser = argparse.ArgumentParser(description="Convierte datos crudos de OSM en el mapa en metros.")
    parser.add_argument("--name", default="coltejer", help="nombre de la zona")
    args = parser.parse_args()

    raw_path = RAW_FOLDER / "{}.json".format(args.name)
    meta_path = RAW_FOLDER / "{}.meta.json".format(args.name)
    if not raw_path.exists() or not meta_path.exists():
        print("Falta {} o {}. Corre primero download_osm.py.".format(raw_path.name, meta_path.name))
        return 1

    meta = json.loads(meta_path.read_text(encoding="utf-8"))
    raw = json.loads(raw_path.read_text(encoding="utf-8"))
    lat0, lon0 = meta["centro"]["lat"], meta["centro"]["lon"]
    half_size = float(meta["medio_lado_m"])
    limit = half_size + CLIP_MARGIN_METERS
    project = make_projector(lat0, lon0)

    streets, buildings, trams, parks = [], [], [], []
    warnings, skipped = [], {"calles": 0, "edificios": 0, "parques": 0}
    street_overrides, override_problems = load_street_overrides(args.name)
    warnings.extend("correcciones de calles: " + problem for problem in override_problems)
    overrides_applied = set()

    for element in raw["elements"]:
        tags = element.get("tags", {})
        osm_id = element["id"]
        geometry = element.get("geometry")

        if "building" in tags:
            if element["type"] == "relation":
                rings = outer_rings(element, project)
            else:
                ring = clean_ring([project(p) for p in geometry]) if geometry else None
                rings = [ring] if ring else []
            if not rings:
                skipped["edificios"] += 1
                warnings.append("edificio {} sin contorno cerrado: se omite".format(osm_id))
                continue
            height, origin, warning = building_height(element)
            if warning:
                warnings.append("edificio {} ({}): {}".format(osm_id, tags.get("name", "sin nombre"), warning))
            for ring in rings:
                cx, cz = centroid(ring)
                if abs(cx) > limit or abs(cz) > limit:
                    continue
                buildings.append({
                    "id": osm_id, "nombre": tags.get("name", ""), "tipo": tags["building"],
                    "altura": height, "altura_origen": origin,
                    "anillo": flat(ring),
                })
        elif "highway" in tags:
            if tags["highway"] in SKIPPED_HIGHWAYS or not geometry:
                continue
            width, width_origin = road_width(tags)
            one_way = tags.get("oneway") == "yes"
            override = street_overrides.get(osm_id)
            if override:
                width, width_origin = float(override["ancho_en_mapa_m"]), "verificado_a_ojo"
                one_way = bool(override.get("sentido_unico", one_way))
                overrides_applied.add(osm_id)
            profile = None
            if override and override.get("piezas"):
                profile = [{"tipo": piece["tipo"], "ancho": float(piece["ancho_m"])} for piece in override["piezas"]]
            points = [project(p) for p in geometry]
            for piece in clip_polyline(points, limit):
                street = {
                    "id": osm_id, "nombre": tags.get("name", ""), "tipo": tags["highway"],
                    "ancho": width, "ancho_origen": width_origin,
                    "sentido_unico": one_way,
                    "puntos": flat(piece),
                }
                if profile:
                    street["perfil"] = profile
                    street["perfil_lado_inicio"] = override.get("lado_inicio", "izquierda")
                    street["perfil_desplazamiento"] = float(override.get("desplazamiento_m", 0.0))
                    street["perfil_extension_fachada"] = float(override.get("extender_hasta_fachadas_m", 0.0))
                    street["perfil_sin_recorte"] = not bool(override.get("recortar_contra_paredes", True))
                streets.append(street)
        elif "railway" in tags:
            if tags["railway"] not in ("tram", "light_rail", "rail") or not geometry:
                continue
            points = [project(p) for p in geometry]
            for piece in clip_polyline(points, limit):
                trams.append({"id": osm_id, "nombre": tags.get("name", ""), "tipo": tags["railway"],
                              "puntos": flat(piece)})
        elif "leisure" in tags:
            ring = clean_ring([project(p) for p in geometry]) if geometry and geometry[0] == geometry[-1] else None
            if not ring:
                skipped["parques"] += 1
                continue
            cx, cz = centroid(ring)
            if abs(cx) <= limit and abs(cz) <= limit:
                parks.append({"id": osm_id, "nombre": tags.get("name", ""), "tipo": tags["leisure"],
                              "anillo": flat(ring)})

    output = {
        "zona": args.name,
        "origen": {"lat": lat0, "lon": lon0},
        "medio_lado_m": half_size,
        "ejes": "x = este, z = norte, metros desde el origen; puntos y anillos son listas planas x0,z0,x1,z1,...",
        "fuente": "Datos (c) colaboradores de OpenStreetMap, ODbL. Descargados: {}.".format(
            meta.get("descargado_utc")),
        "calles": streets,
        "edificios": buildings,
        "tranvia": trams,
        "parques": parks,
    }

    OUT_FOLDER.mkdir(parents=True, exist_ok=True)
    out_path = OUT_FOLDER / "{}.map.json".format(args.name)
    out_path.write_text(json.dumps(output, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")

    origins = {}
    for b in buildings:
        origins[b["altura_origen"]] = origins.get(b["altura_origen"], 0) + 1
    print("Zona {}: {} calles, {} edificios, {} tramos de tranvia, {} parques".format(
        args.name, len(streets), len(buildings), len(trams), len(parks)))
    print("Alturas de edificios por origen: {}".format(origins))
    if street_overrides:
        print("Calles corregidas a mano: {} de {} vias".format(len(overrides_applied), len(street_overrides)))
        for way_id in sorted(set(street_overrides) - overrides_applied):
            warnings.append("correccion de la via {} ({}): esa via no esta en los datos descargados".format(
                way_id, street_overrides[way_id].get("nombre", "?")))
    for warning in warnings:
        print("  AVISO: {}".format(warning))
    print("Escrito: {} ({:.0f} KB)".format(out_path.relative_to(REPO_ROOT), out_path.stat().st_size / 1024))
    return 0


if __name__ == "__main__":
    sys.exit(main())
