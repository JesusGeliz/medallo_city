# Medellín Open World (título de trabajo)

Juego de mundo abierto ambientado en el centro de Medellín, Colombia. Meta de la primera versión: un personaje, una zona pequeña pero fiel a la realidad, y un mundo que se siente vivo.

## Estado

Fase actual: **Pre-producción**. Motor: Unity 6.3 LTS con C# (ver `docs/decisions/0001-motor-de-juego.md`). Para instalar el entorno, empieza por `docs/SETUP.md`.

## Estructura

| Carpeta | Contenido |
|---|---|
| `game/` | Proyecto del motor (se crea cuando se decida el motor). |
| `tools/osm-pipeline/` | Scripts que convierten datos de OpenStreetMap en datos listos para el motor. Deben poder repetirse con un solo comando. |
| `data/osm/raw/` | Descargas originales de OpenStreetMap (no se editan a mano). |
| `art-source/` | Archivos fuente de arte (Blender, Substance, PSD...). Van por Git LFS. |
| `docs/` | Documentación, hoja de ruta y decisiones técnicas. |
| `docs/decisions/` | Registros de decisiones (una por archivo, numeradas). |

## Documentos clave

- `docs/SETUP.md`: instalación del entorno (Unity, VS Code, Git, GitHub) paso a paso.
- `docs/ROADMAP.md`: fases del proyecto y criterios para pasar de una a otra.
- `docs/CONTRIBUTING.md`: reglas de trabajo con Git, commits y calidad de código.
- `SECURITY.md`: cómo se protege el proyecto.
- `ATTRIBUTION.md`: créditos y licencias de datos y herramientas de terceros.

## Requisitos para trabajar

- Git y Git LFS (`git lfs install` una sola vez por máquina, antes del primer commit con archivos grandes).
- Unity Hub con Unity 6.3 LTS y Visual Studio Code con la extensión de Unity (detalles en `docs/SETUP.md`).

## Licencia

Todos los derechos reservados. Ver `LICENSE`.
