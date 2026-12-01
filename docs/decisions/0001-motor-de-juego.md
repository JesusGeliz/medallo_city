# 0001. Motor de juego

Estado: **Propuesta, pendiente de decisión**
Fecha: 2026-11-30

## Contexto

Mundo abierto con una ciudad real (centro de Medellín), creado inicialmente por una sola persona, con mapa generado a partir de datos de OpenStreetMap.

## Opciones

### Unreal Engine 5
- Gratis hasta US$1 millón de ingresos brutos del juego; después, 5 % de regalías sobre lo que pase de ese millón (las ventas en Epic Games Store no pagan regalías).
- Incluye World Partition: carga y descarga por distancia las partes del mundo. La documentación oficial cita el mapa "Big City" del proyecto City Sample como referencia de configuración para ciudades grandes.
- Hay plugins que importan datos de OpenStreetMap y generan calles y edificios; un ejemplo de terceros genera 4×4 km de Miami a partir de OSM.
- Experiencias de comunidad mixtas sobre rendimiento en mundos grandes. Se recomienda probar siempre en builds reales, no solo en el editor.
- Lenguajes: C++ y Blueprints.

### Unity 6
- Personal es gratis hasta US$200.000 de ingresos y financiación anuales; sobre eso se requiere Pro (US$2.310 por puesto al año en 2026). La tarifa por instalación (Runtime Fee) fue cancelada.
- Permite mundos abiertos grandes, pero el streaming por celdas y por niveles requiere sistemas propios o de terceros.
- Lenguaje: C#.

## Criterios para decidir

1. Capacidad del computador de desarrollo (UE5 exige más hardware).
2. Lenguaje con el que el equipo se siente más cómodo (C# vs C++/Blueprints).
3. Cuánto del streaming de mundo abierto se quiere recibir hecho.
4. Reglas de licencia al vender.

## Decisión

Pendiente. Hacer un prototipo corto de la fase 1 en el motor candidato antes de confirmar.

## Fuentes

- https://www.unrealengine.com/license
- https://dev.epicgames.com/documentation//unreal-engine/world-partition-in-unreal-engine
- https://unity.com/runtime-fee
- https://unity.com/legal/editor-terms-of-service/software
- https://forums.unrealengine.com/t/miami-city-environment/2856143
