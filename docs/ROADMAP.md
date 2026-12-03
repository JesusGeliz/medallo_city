# Hoja de ruta

Principio: validar primero, escalar después. Cada fase termina con algo jugable y con criterios claros para pasar a la siguiente. Los prototipos se pueden descartar sin culpa.

Última revisión: 2 de diciembre de 2026.

## Fase 0: Decisiones base (completa)
- [x] Elegir motor: Unity 6.3 LTS con C# (`docs/decisions/0001-motor-de-juego.md`).
- [x] Instalar el entorno siguiendo `docs/SETUP.md`.
- [x] Crear el proyecto de Unity dentro de `game/` (`game/MedalloCity/`).
- [x] Verificar que Git LFS funciona: las texturas y los modelos del personaje (`.png`, `.fbx`) ya se suben por LFS.
- [x] Subir el repositorio a GitHub (privado).

## Fase 1: Prototipo (mapa gris)
- [x] Personaje básico: caminar, correr, saltar, cámara. Hecho y probado a mano: además se agacha, da el giro de 180 corriendo, frena caminando y corriendo (con trote de arranque y de frenado) y tiene tres saltos con su aterrizaje. Modelo de MakeHuman y animaciones de Mixamo (ver `ATTRIBUTION.md`).
- [ ] Mapa de cajas de 2 o 3 cuadras del centro de Medellín, con escala real. Hay una escena de prueba (`Assets/Scenes/Prototype_Greybox.unity`, creada con `Assets/Editor/GreyboxSceneBuilder.cs`), pero sus medidas son ilustrativas, no las reales; falta pasarla a escala real.
- Criterio de salida: moverse por las cuadras se siente bien y la escala es correcta.

Pendientes menores del personaje (no bloquean la fase): pies al suelo con IK, probar los clips que empiezan con el pie izquierdo del otro lado (espejo), caída y tropiezo.

## Fase 2: Pipeline del mapa
- [ ] Descargar datos de OpenStreetMap de esas cuadras a `data/osm/raw/`.
- [ ] Script en `tools/osm-pipeline/` que genera calles y volúmenes de edificios.
- [ ] Documentar cada paso para poder repetirlo con otras cuadras.
- Criterio de salida: agregar una cuadra nueva toma un comando, no trabajo manual.

## Fase 3: Vertical slice
- [ ] Las mismas cuadras con una capa delgada de cada cosa: escenario real, vida (vendedores, gente, tráfico) y 2 o 3 interacciones.
- Criterio de salida: se puede jugar unos minutos y dice "esto es Medellín".

## Fase 4: Expansión
- Más cuadras, mejor arte, más sistemas, una versión a la vez. Se detalla al terminar la fase 3.
