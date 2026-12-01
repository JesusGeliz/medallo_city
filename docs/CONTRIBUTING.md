# Guía de trabajo

## Git

- Rama principal: `main`. Cambios pequeños y frecuentes, con ramas cortas para cosas grandes o riesgosas.
- Un commit = un cambio con sentido. Mensajes en imperativo y claros: `Agrega script de descarga de OSM`.
- Antes de commitear: que el proyecto abra y compile, y que no se suban secretos.
- Etiquetas (`tags`) para versiones jugables: `v0.1.0`, `v0.2.0`...

## Código

- Una responsabilidad por archivo o módulo; nombres descriptivos.
- Nada de números mágicos: constantes con nombre (por ejemplo, la altura de un andén).
- Los scripts de `tools/` deben ser repetibles: mismos datos de entrada, mismo resultado.
- Registrar errores con mensajes que digan qué falló y dónde, para poder corregirlos rápido.
- Pruebas automáticas para la lógica de los scripts de `tools/` desde que existan.

## Decisiones técnicas

- Toda decisión importante se escribe en `docs/decisions/NNNN-titulo.md`: contexto, opciones, decisión y fuentes.
- Si se cambia una decisión, no se borra la anterior: se crea una nueva que la reemplaza.

## Datos y arte

- `data/osm/raw/` guarda descargas originales; lo generado va aparte y se puede regenerar.
- Los archivos binarios grandes pasan por Git LFS (ver `.gitattributes`).
