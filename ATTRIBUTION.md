# Atribuciones y licencias de terceros

## OpenStreetMap

Datos de mapa: © Colaboradores de OpenStreetMap, disponibles bajo la Open Database License (ODbL).
https://www.openstreetmap.org/copyright

Obligaciones, según la documentación de OpenStreetMap:
- Mostrar el crédito "Map data from OpenStreetMap" o "© OpenStreetMap" (en un juego se puede poner en pantalla de inicio, en el juego o en los créditos).
- Dejar claro que los datos están disponibles bajo la ODbL.
- Si se distribuyen los datos o una base de datos derivada, hacerlo bajo la ODbL.

PENDIENTE antes de vender el juego: decidir con un abogado si el mapa generado cuenta como "obra producida" o como "base de datos derivada". La comunidad de OSM discute este punto.

## Animaciones: Mixamo (Adobe)

Las animaciones del personaje vienen de Mixamo, un servicio de Adobe: https://www.mixamo.com

Se usan estos 14 clips, en `game/MedalloCity/Assets/Characters/` (cada archivo se llama `textures@<nombre del clip>.fbx`):
Breathing Idle, Crouched To Sprinting, Crouched Walking, Crouching Idle, Dribble, Forward Jump, Jump, Jumping, Run To Stop, Running, Running Turn 180, Standard Run, Stop Walking y Walking.

El archivo `textures@T-Pose.fbx` es el modelo del personaje en pose T, que se subió a Mixamo para animarlo (ver la sección de MakeHuman).

Licencia, según las preguntas frecuentes de Adobe (https://helpx.adobe.com/creative-cloud/faq/mixamo-faq.html), consultadas en diciembre de 2026:
- Los personajes y las animaciones de Mixamo se pueden usar sin pagar regalías en proyectos personales, comerciales y sin fines de lucro, incluidos los videojuegos.
- No se exige poner crédito. Se deja constancia aquí de todos modos, y conviene mencionar a Mixamo en los créditos del juego.
- La restricción que importa: no se pueden redistribuir los archivos crudos de personajes o animaciones por sí solos (por ejemplo, paquetes de assets para vender o regalar). Dentro de un juego terminado está permitido.

PENDIENTE antes de hacer público este repositorio: hoy es privado y contiene los `.fbx` de Mixamo tal cual. Si se hiciera público, esos archivos quedarían al alcance de cualquiera y eso podría contar como redistribuirlos. Antes de publicarlo, sacar los `.fbx` de Mixamo del repositorio (o dejar que cada colaborador los descargue de Mixamo) y volver a revisar los términos de Adobe, que pueden haber cambiado.

## Personaje: MakeHuman

El cuerpo del personaje se creó con MakeHuman (https://static.makehumancommunity.org). Según su página de licencia, los assets que trae el programa se comparten bajo CC0, y lo que se exporta desde él queda también bajo CC0: se puede usar en un juego comercial sin pedir permiso y sin dar crédito. Se menciona aquí por cortesía.

PENDIENTE: confirmar que las prendas y texturas usadas son de los assets del propio MakeHuman (CC0) y no de los repositorios de contribuciones de usuarios, donde algunos assets son CC-BY y sí exigen crédito. Las que usa el personaje son: ropa `male_elegantsuit01`, zapatos `shoes03`, pantalón corto `short04`, cejas `eyebrow008`, dientes `teeth_base`, lengua `tongue01`, y la textura de piel `middleage_lightskinned_male`. Si alguna viene de un repositorio de usuarios, agregar aquí el autor y la licencia.

## Otros

(Agregar aquí cada plugin, asset o fuente de terceros con su licencia y enlace.)
