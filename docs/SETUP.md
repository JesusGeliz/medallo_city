# Guía de instalación y primer arranque

Entorno decidido: **Unity 6.3 LTS** + **C#** + **Visual Studio Code** + **Git con Git LFS**. Esta guía supone Windows (portátil HP Victus). Los pasos son para hacerlos una sola vez.

## Cómo se reparte el trabajo

- Claude escribe el código C#, los scripts de `tools/`, la documentación y la estructura del repositorio.
- Tú haces lo que ocurre dentro del editor de Unity (instalar, abrir el proyecto, arrastrar objetos, darle Play) y me cuentas qué ves o qué error sale. Te guío paso a paso.

## 1. Instalar Git y Git LFS

1. Instala Git para Windows desde https://git-scm.com. Normalmente trae Git LFS incluido.
2. Abre una terminal (PowerShell) y comprueba:
   ```
   git --version
   git lfs version
   ```
   Si `git lfs version` falla, instala Git LFS desde https://git-lfs.com.
3. Configura tu identidad (una sola vez por equipo):
   ```
   git config --global user.name "Tu Nombre"
   git config --global user.email "tu-correo@ejemplo.com"
   git lfs install
   ```

## 2. Instalar Unity Hub y Unity 6.3 LTS

Según la página de soporte de Unity, 6.3 LTS es la versión LTS más reciente y tiene soporte hasta diciembre de 2027. Usa una LTS: es la opción estable para un proyecto largo.

1. Descarga e instala Unity Hub desde https://unity.com/download y crea tu cuenta de Unity.
2. En el Hub, activa la licencia **Personal** (gratis; sirve mientras tus ingresos y financiación anuales no pasen de US$200.000; ver `docs/decisions/0001-motor-de-juego.md`).
3. En el Hub: **Installs** > **Install Editor** > pestaña **Official releases** > elige **Unity 6.3 LTS** > **Install**.
4. En módulos, no necesitas nada extra para jugar en tu computador (Windows). Más adelante se pueden añadir desde **Manage modules**.

Requisitos oficiales de Unity 6.3 en Windows: Windows 10 versión 21H1 o más nueva, GPU compatible con DX10/11/12 o Vulkan con drivers oficiales, y 8 GB de RAM recomendados (proyectos grandes necesitan más). Tu equipo cumple, pero queda justo: ver "Consejos para 8 GB de RAM" abajo.

## 3. Instalar Visual Studio Code

1. Instala VS Code desde https://code.visualstudio.com.
2. Dentro de VS Code, abre Extensiones e instala **Unity** (publicada por Microsoft). Esa extensión instala sus dependencias, incluido C# Dev Kit.

## 4. Traer el repositorio y subirlo a GitHub (respaldo privado)

1. Descomprime `medellin-open-world.tar.gz` en una carpeta tuya, por ejemplo `C:\Proyectos\`. (Windows 10 y 11 traen `tar`: `tar -xzf medellin-open-world.tar.gz` en PowerShell.)
2. Entra a la carpeta y corrige el autor de los commits iniciales, que tienen un usuario genérico (hazlo antes de subirlos, con tu identidad ya configurada en el paso 1):
   ```
   cd medellin-open-world
   git rebase --root --exec "git commit --amend --reset-author --no-edit"
   ```
3. En GitHub crea un repositorio **privado** vacío (sin README, sin .gitignore, sin licencia) y activa la verificación en dos pasos en tu cuenta.
4. Conéctalo y súbelo (cambia la URL por la tuya):
   ```
   git remote add origin https://github.com/TU-USUARIO/medellin-open-world.git
   git push -u origin main
   ```
5. Abre la carpeta en VS Code (`code .`) para ver la documentación.

## 5. Crear el proyecto de Unity dentro de `game/`

1. En el Hub: **Projects** > **New project**.
2. Elige la versión 6.3 LTS y una plantilla 3D con URP (en Unity 6 aparece como "Universal 3D"; URP es el render ligero y el que más le conviene a tu equipo, esto es recomendación mía, no sale de las fuentes).
3. Nombre: `game`. Ubicación: la carpeta `medellin-open-world`.
4. Si el Hub se queja porque `game/` ya existe, crea el proyecto en otra carpeta y mueve su contenido a `game/`, de modo que `Assets`, `Packages` y `ProjectSettings` queden directamente dentro de `game/`.
5. En Unity: **Edit > Project Settings > Editor** y verifica:
   - **Version Control Mode:** Visible Meta Files.
   - **Asset Serialization Mode:** Force Text.
   Luego **File > Save Project**. Esto hace que los archivos se puedan comparar y fusionar en Git.

## 6. Conectar Unity con VS Code

1. En Unity: **Window > Package Manager** (o Packages) y confirma que el paquete **Visual Studio Editor** esté en la versión 2.0.20 o superior. No uses el paquete antiguo "Visual Studio Code Editor", ya no tiene mantenimiento.
2. **Edit > Preferences > External Tools** > **External Script Editor** > elige **Visual Studio Code**.
3. Haz doble clic en un script C# y debe abrirse en VS Code.

## 7. Primer commit con el proyecto

En la carpeta del repositorio:
```
git status
```
No deben aparecer `Library/`, `Temp/` ni `Logs/` (el `.gitignore` los excluye). Sí deben aparecer `game/Assets`, `game/Packages` y `game/ProjectSettings`, **incluyendo los archivos `.meta`** (nunca los ignores: Unity los usa para mantener las referencias entre objetos).

```
git add -A
git commit -m "Agrega proyecto Unity vacio"
git push
```

Prueba rápida de Git LFS: copia cualquier imagen `.png` a `game/Assets`, haz `git add -A` y ejecuta `git lfs ls-files`. Debe aparecer en la lista.

## 8. Opcional: fusión inteligente de escenas

Unity trae una herramienta, UnityYAMLMerge, que ayuda a fusionar escenas y prefabs. Se configura en `.gitconfig` con la ruta de tu instalación, y hay que revisar la ruta cada vez que cambies de versión de Unity. Como trabajas solo y con ramas cortas, déjalo para cuando haga falta.

## Consejos para 8 GB de RAM

- Cierra el navegador y otros programas pesados mientras Unity está abierto.
- Usa VS Code (ya lo elegimos) en vez de Visual Studio completo.
- Trabaja con pocas cuadras a la vez y gráficos simples (es el plan de la fase 1).
- Diseñaremos el mapa en trozos (por cuadras) desde el principio, para cargar solo lo cercano al personaje.
- Subir la RAM a 16 GB es la mejora más útil a futuro; revisa en las especificaciones de tu modelo exacto si se puede ampliar.

## Si algo falla

Copia el mensaje de error completo y pégalo en el chat, con el nombre del paso. Con eso se corrige rápido.
