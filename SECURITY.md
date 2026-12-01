# Seguridad del proyecto

Ninguna medida impide por completo que un juego publicado sea copiado o modificado. El objetivo es reducir el riesgo y tener respaldo legal y técnico.

## Cuentas y repositorio

- Repositorio **privado** en el proveedor de Git.
- Verificación en dos pasos en todas las cuentas (Git, correo, tienda de motor).
- Nunca guardar contraseñas, llaves o tokens en el repositorio (`.gitignore` ya excluye `.env` y llaves).
- Acceso con el mínimo de personas necesario; revisar accesos cada cierto tiempo.

## Respaldo

- Mantener al menos una copia adicional del repositorio en otro proveedor o disco, además del principal.
- Los archivos grandes van por Git LFS: confirmar que el respaldo también los incluye.

## Protección legal (Colombia)

- El derecho de autor existe desde la creación de la obra; el registro ante la Dirección Nacional de Derecho de Autor (DNDA) lo refuerza como prueba.
- Según la DNDA, se recomienda registrar el videojuego terminado como software. Confirmar requisitos vigentes en https://derechodeautor.gov.co antes de hacerlo.
- Conservar el historial de commits y las fechas: sirven como evidencia de autoría.

## Antes de publicar

- Revisar licencias de todo lo de terceros (ver `ATTRIBUTION.md`).
- Investigar medidas anti-copia y anti-trampas propias de la plataforma de distribución elegida.
