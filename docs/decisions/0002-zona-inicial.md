# 0002. Zona inicial del mapa

Estado: **Aceptada** (2026-12-02)
Fecha: 2026-12-02

## Contexto

La fase 1 pide un mapa de 2 o 3 cuadras del centro de Medellín con escala real, y la fase 2 un pipeline que lo genere desde OpenStreetMap. Falta decidir qué zona es la primera.

## Decisión

La primera zona son **3 cuadras hacia cada lado del edificio Coltejer**, en el centro de Medellín (un recuadro de unos 700 m × 700 m).

Motivos:
- El Coltejer es un punto muy reconocible del centro: es el edificio más alto de Medellín, con 175 m.
- Está cerca de la estación San Antonio, así que la zona se puede extender después a lo largo del tranvía de Ayacucho (Línea T), que fue la zona que se quería recorrer al final.
- Tres cuadras por lado mantiene el prototipo pequeño para el equipo de desarrollo (8 GB de RAM; ver 0001). La idea de cinco cuadras queda para cuando las tres funcionen.

## Lo que NO está confirmado

- **El centro exacto.** Se usan las coordenadas de Wikipedia (6.25000, -75.56611), redondeadas al segundo de arco, así que pueden estar corridas unas decenas de metros. El script de descarga busca el Coltejer en OpenStreetMap e imprime su posición real; si difiere, se corrige el centro.
- **La dirección.** Las fuentes consultadas lo ubican en la avenida La Playa con la carrera Junin (Alcaldía de Medellín) y en la calle 52 número 42 (ficha de Google). No está en la avenida Primero de Mayo con Carabobo: eso se dijo de memoria en una conversación y era un error.
- **El tamaño de una cuadra.** El recuadro de 350 m desde el centro supone cuadras de unos 100 m; es una estimación. Se mide con las calles reales descargadas, y si resulta distinto, se ajusta el recuadro (`--half-size`) para que sean de verdad 3 cuadras.
- **El recorrido del tranvía** (calle exacta, estaciones y cuál es la última). Se confirma sobre los datos de OpenStreetMap cuando se extienda la zona.

## Consecuencias

- El primer paso de la fase 2 es `tools/osm-pipeline/download_osm.py`, que guarda los datos crudos en `data/osm/raw/coltejer.json` junto a un archivo de metadatos con la fecha, el recuadro y la consulta usada.
- Los datos son de OpenStreetMap (ODbL): se cumple lo anotado en `ATTRIBUTION.md`.
- Extender la zona (más cuadras, el tranvía) es repetir el comando con otros valores, que es justo el criterio de salida de la fase 2.

## Fuentes

- https://www.medellin.gov.co/es/sala-de-prensa/noticias/el-edificio-coltejer-la-aguja-que-acaricia-las-nubes-de-medellin/
- https://en.wikipedia.org/wiki/Coltejer_Building
- https://www.elcolombiano.com/cultura/edificios-iconicos-del-centro-de-medellin-MD11742284
