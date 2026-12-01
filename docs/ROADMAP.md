# Hoja de ruta

Principio: validar primero, escalar después. Cada fase termina con algo jugable y con criterios claros para pasar a la siguiente. Los prototipos se pueden descartar sin culpa.

## Fase 0: Decisiones base
- [x] Elegir motor: Unity 6.3 LTS con C# (`docs/decisions/0001-motor-de-juego.md`).
- [ ] Instalar el entorno siguiendo `docs/SETUP.md`.
- [ ] Crear el proyecto de Unity dentro de `game/`.
- [ ] Verificar que Git LFS funciona con un archivo de prueba.
- [ ] Subir el repositorio a GitHub (privado).

## Fase 1: Prototipo (mapa gris)
- [ ] Personaje básico: caminar, correr, saltar, cámara.
- [ ] Mapa de cajas de 2 o 3 cuadras del centro de Medellín, con escala real.
- Criterio de salida: moverse por las cuadras se siente bien y la escala es correcta.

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
