# Pipeline de OpenStreetMap

Convierte datos de OpenStreetMap (y, opcionalmente, del catastro de Medellín) en el mapa del juego. Se hace por pasos; cada uno se puede repetir con otra zona.

Requisito: Python 3.8 o más nuevo. No hay que instalar nada más.

## Paso 1: descargar (`download_osm.py`)

Baja las calles, los edificios, el tranvía y los parques de un recuadro alrededor de un punto y los guarda sin tocar en `data/osm/raw/`.

Desde la raíz del repositorio:

```
python tools/osm-pipeline/download_osm.py --dry-run
python tools/osm-pipeline/download_osm.py
```

El primero solo muestra el recuadro y la consulta. El segundo descarga y escribe dos archivos:
- `data/osm/raw/coltejer.json`: los datos de OpenStreetMap.
- `data/osm/raw/coltejer.meta.json`: fecha de la descarga, centro, recuadro, cantidad de elementos y la consulta usada.

Opciones: `--name` (nombre de la zona), `--lat` y `--lon` (centro), `--half-size` (medio lado del recuadro en metros; por defecto 350, unos 700 m × 700 m).

Los servidores de Overpass fallan de vez en cuando (502, timeout); el script reintenta solo y prueba un segundo servidor.

La zona por defecto y lo que falta confirmar de ella están en `docs/decisions/0002-zona-inicial.md`.

## Paso 2: convertir a metros (`transform_osm.py`)

Lee los datos crudos del paso 1 y escribe `game/MedalloCity/Assets/Map/coltejer.map.json`, el archivo que lee Unity:

```
python tools/osm-pipeline/transform_osm.py
```

El mapa queda en metros desde el centro de la zona (x = este, z = norte) y conserva la orientación real de las calles. Trae calles con ancho, edificios con altura, tramos de tranvía y parques. Los puntos y contornos son listas planas (`x0, z0, x1, z1, ...`) porque el lector de Unity no entiende listas de listas.

Qué es dato real y qué es estimación:
- **Altura de edificios.** Cada edificio dice su origen en `altura_origen`: `osm` (etiqueta height), `pisos` (pisos × 3,5 m), `conocida` (puesta a mano, con fuente), `catastro` (solo en el paso 2b) o `estimada`. En el Coltejer, de 135 edificios solo 12 traen pisos o altura en OpenStreetMap; el resto queda como `estimada`, un valor inventado entre 9 y 18 m que **no es real**.
- **Ancho de calles.** Si OpenStreetMap no lo trae, se estima por tipo de vía y número de carriles (3,3 m por carril). Las calles revisadas en el terreno se corrigen en `data/osm/overrides/coltejer.calles.json` (ver abajo) y quedan con `ancho_origen: "verificado_a_ojo"`.
- El script avisa cuando una etiqueta no cuadra (por ejemplo, una altura que contradice los pisos).

### Correcciones a mano de las calles (`data/osm/overrides/`)

`data/osm/overrides/coltejer.calles.json` guarda las calles que se han revisado con Google Maps / Street View, una manzana a la vez. Cada entrada trae el id de la vía de OpenStreetMap (`osm_way_ids`), el ancho que dibuja el juego (`ancho_en_mapa_m`), la sección completa de un lado a otro (`piezas`: acera, bancas, plantas, bordillo, calzada, ciclovía) y el contraste con los contornos de edificios de OpenStreetMap. `transform_osm.py` las aplica solo y comprueba que `ancho_total_m` sea la suma de las piezas.

Son medidas **a ojo** (error de uno o dos metros), no medidas con regla. La calle sale en `coltejer.map.json` con `ancho` (la calzada, o todo el piso en una calle peatonal), `sentido_unico` y un `perfil` con sus piezas. `MapLoader` dibuja cada pieza como una losa con altura y collider (acera y bordillo a 15 cm, ciclovía a 10 cm, plantas, bancas y puestos); la calzada sigue siendo la cinta de la calle, centrada en el eje de OpenStreetMap salvo que la corrección traiga `desplazamiento_m`: entonces toda la sección (calzada incluida) se corre esos metros hacia el lado de la última pieza, porque el eje de OpenStreetMap no siempre cae en el medio real de la calle (calle 52: 3,1 m, para que la acera quede pegada a la pared del Coltejer). Con `extender_hasta_fachadas_m`, las piezas de los extremos de la sección se estiran hasta tocar la pared de los edificios cuando queda cerca. `MapLoader` además corta toda la sección contra las paredes de los edificios (nada se mete dentro de una estructura) y quita las líneas de OpenStreetMap (cruces peatonales, aceras, ciclorrutas) que caen dentro de la sección de una calle corregida. Con `recortar_contra_paredes: false` (carrera 47) las piezas conservan su ancho aunque un edificio sobresalga, porque los contornos de los datos pueden estar mal, y la acera llega, en cada lado, hasta la pared más retirada que haya a 60 m a lo largo de la calle (con tope de `extender_hasta_fachadas_m`), para rellenar los huecos con la misma superficie. Esto no incluye todavía los parques ni las calles sin corrección: ahí lo que queda bajo un edificio solo se oculta tras sus paredes. Una corrección se aplica a toda la vía de OpenStreetMap, aunque se haya medido solo el tramo junto a la manzana.

Primera manzana revisada (Coltejer): calle 52 (en OpenStreetMap, "Avenida de Greiff"), carrera 49 peatonal, carrera 47 y avenida Maracaibo (en OpenStreetMap, "Calle 53"). Que Maracaibo sea la calle 53 y que Greiff sea la calle 52 salen de la posición y de la descripción, y falta confirmarlos con una fuente oficial.

## Paso 2b (opcional): mezclar con el catastro (`download_catastro.py` y `merge_catastro.py`)

La Alcaldía de Medellín publica el catastro (capa `Construccion`, servicio ArcGIS `VC_Catastro/MapServer/2`) con el contorno y el número de pisos de cada construcción. Sirve para que casi todos los edificios tengan altura de datos y no inventada.

```
python tools/osm-pipeline/download_catastro.py
python tools/osm-pipeline/merge_catastro.py
```

- `download_catastro.py` baja la zona en una rejilla de 7 × 7 celdas (una consulta grande da error 503) y escribe `data/catastro/raw/coltejer.catastro.json` y su `.meta.json`. Quita las construcciones repetidas entre celdas.
- `merge_catastro.py` lee ese archivo y el mapa del paso 2, y escribe `game/MedalloCity/Assets/Map/coltejer.catastro.map.json` (mismo formato, con `con_catastro: true`).

Cómo mezcla:
- Los polígonos del catastro pasan a ser los edificios. Altura = pisos × 3,5 m (`altura_origen: "catastro"`). Sin pisos queda `estimada`.
- Un edificio de OpenStreetMap cubierto en la mitad o más por el catastro se descarta (sería el mismo edificio dos veces); los que el catastro no cubre se conservan.
- De OpenStreetMap se aprovechan los nombres y las alturas puestas a mano (el Coltejer, 175 m).
- Polígonos casi idénticos se reducen al de más pisos, los de menos de 4 m² se descartan y los contornos se simplifican a 0,25 m.
- Al final imprime una tabla de edificios con nombre comparando la altura de OpenStreetMap con la del catastro y marca `NO CUADRAN` donde difieren mucho.

Límites conocidos: los patios interiores (huecos) no se respetan, el edificio queda macizo; los polígonos del catastro son de predio y pueden solaparse; 3,5 m por piso es una aproximación.

**Licencia sin verificar.** Todavía no se ha confirmado bajo qué términos se pueden redistribuir los datos del catastro. Por eso `data/catastro/` y `*.catastro.map.json` están en `.gitignore` y **no se suben al repositorio**. Cada quien los genera en su computador. Hay que revisar la licencia (GeoMedellín / MEData) antes de publicarlos.

## Paso 3: leer el mapa en Unity (`Assets/Scripts/Map/` y `Assets/Editor/MapSceneTools.cs`)

Con la escena abierta, el menú **Medallo City > Agregar mapa real (Coltejer) a la escena** agrega un objeto `Mapa_Coltejer` con el componente `MapLoader`, apaga las cuadras grises de prueba y pone al jugador en una calle cerca del Coltejer.

Si existe `Assets/Map/coltejer.catastro.map.json` (paso 2b), el menú lo asigna y `MapLoader` lo usa; si no existe, usa el mapa de solo OpenStreetMap. En un clon nuevo, sin el catastro, todo sigue funcionando. Después de generar el archivo del catastro hay que volver a correr el menú.

El mapa **no se guarda dentro de la escena**: se construye cada vez que se presiona Play a partir del `.map.json`. Si cambias los datos, no hay que rehacer nada en la escena.

Colores de los edificios: naranja = altura conocida, azul = altura sacada de datos (OpenStreetMap, pisos o catastro), gris = altura estimada (no real).

Estado: el código compila y corre en Unity 6.3 (confirmado al abrir el mapa en Play), pero solo se ha revisado a simple vista; falta compararlo con la ciudad real.

## Paso 4 (opcional): ensanchar un edificio (`ensanchar_mapa.py`)

Corre siempre al final, después de los pasos 2 y 2b:

```
python tools/osm-pipeline/transform_osm.py
python tools/osm-pipeline/merge_catastro.py
python tools/osm-pipeline/ensanchar_mapa.py
```

Lee `data/osm/overrides/coltejer.ensanche.json` y lo aplica a `coltejer.map.json` y a `coltejer.catastro.map.json`. Sirve cuando un edificio sale más angosto en los datos que en la vida real: se traza una línea de corte que atraviesa el edificio (perpendicular a una calle de referencia) y todo lo que queda a su derecha se corre esos metros. Los edificios de la lista se estiran; los demás edificios y parques se corren enteros; las calles y el tranvía se corren punto por punto, así que una calle que cruza el corte se alarga sin cambiar su sección. Lo que queda a la izquierda no se toca.

Primer ensanche (Coltejer): 13,2 m, que es el ancho del pasaje junto al edificio (17 pasos del personaje en Unity; el Coltejer mide 47 pasos, unos 36,5 m en los datos, o sea 0,78 m por paso). Los dos contornos del Coltejer (OpenStreetMap y catastro) se estiran completos, torre incluida, porque los datos no separan la base de la torre.

El corrimiento se hace una sola vez: el mapa queda con la marca `ensanche_aplicado` y el script salta los mapas ya marcados. `merge_catastro.py` se niega a leer un mapa marcado; para rehacer, corre otra vez `transform_osm.py` y los pasos siguientes.

## Paso 5 (opcional): detallar edificios (`detallar_edificios.py`)

Corre al final de todo, después del paso 4:

```
python tools/osm-pipeline/detallar_edificios.py
```

Lee `data/osm/overrides/coltejer.edificios.json` y escribe un campo `frente` en los edificios de la lista (en `coltejer.map.json` y en `coltejer.catastro.map.json`): cuál arista del contorno es el frente (la que mira a la calle de referencia) y los datos del detalle. Unity (`MapFacadeBuilder.cs`) dibuja ese frente con una curva suave en la base (se mete 1 paso, 0,78 m, en los primeros 7 m de altura y de ahí sube derecho), un muro de vidrio azul oscuro, una franja de madera oscura en el primer piso y columnas de concreto que abajo se abren en diagonal. Los costados quedan lisos, de color blanco hueso, y el remate de la cima sigue plano. Se puede repetir sin problema.

Primer edificio: el Coltejer (frente de la calle 52). Medidas a ojo, tomadas de fotos de Street View y de las que mandó Jesús; el alto de la curva supone un personaje de 1,75 m. Falta el costado de la carrera 49, el remate inclinado de la cima y la cerca de paneles de la calle.

## Licencia de los datos

Datos © colaboradores de OpenStreetMap, bajo la ODbL. Ver `ATTRIBUTION.md`.
Catastro: Subsecretaría de Catastro, Alcaldía de Medellín; licencia sin verificar (ver paso 2b).
