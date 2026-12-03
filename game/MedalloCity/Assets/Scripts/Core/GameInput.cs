using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MedalloCity.Core
{
    /// <summary>
    /// Único punto de lectura de entradas del juego.
    /// Funciona con el Input System nuevo o con el Input Manager clásico, según lo que tenga
    /// activo el proyecto (Project Settings > Player > Active Input Handling).
    /// El control (gamepad) solo funciona con el Input System nuevo.
    /// El resto del código nunca llama a Input directamente: así, cuando se agregue remapeo
    /// de teclas, solo se cambia este archivo.
    /// </summary>
    public static class GameInput
    {
        // El Input Manager clásico entrega el movimiento del mouse en unidades distintas a los
        // píxeles del Input System. Este factor las acerca para que la sensibilidad se sienta igual.
        private const float LegacyMouseScale = 10f;

        // Giro de cámara con teclas o palanca, expresado como "píxeles de mouse por segundo"
        // para poder sumarlo al giro del mouse con la misma sensibilidad.
        private const float KeyboardLookPixelsPerSecond = 900f;
        private const float GamepadLookPixelsPerSecond = 1100f;

        // Palanca izquierda del control: por debajo de este valor (0 a 1) se queda quieto;
        // por encima camina a velocidad normal. Así, mover la palanca poquito no da una
        // caminata en cámara lenta con los pies patinando. Correr se hace aparte, golpeando
        // el botón A (ver RunAmount).
        private const float StickWalkMin = 0.3f;

        // Segundos que la palanca debe quedar suelta para que se deje de correr. Al invertir la
        // dirección de golpe la palanca pasa un instante por el centro, y eso no debe cortar la carrera.
        private const float StickRunReleaseGrace = 0.25f;

        // Correr golpeando A, como en GTA. Cada golpe sube la intensidad de carrera (0 = caminar,
        // 1 = correr a tope). Pasado RunTapHoldSeconds sin golpear, la intensidad baja sola.
        // Con estos valores hacen falta más o menos 2 golpes por segundo para seguir subiendo; con menos
        // golpes la carrera se va apagando hasta caminar.
        private const float RunTapGain = 0.2f;
        private const float RunTapHoldSeconds = 0.5f;
        private const float RunDecayPerSecond = 0.8f;

        // Si se salta mientras se corre (para saltar se suelta A), la carrera se mantiene este tiempo en
        // vez de empezar a bajar: así el salto sale corriendo y se sigue corriendo al aterrizar.
        private const float RunJumpHoldSeconds = 1.3f;

        // Desde esta intensidad se considera que "se está corriendo" (por ejemplo, para elegir el salto corriendo).
        private const float RunThreshold = 0.5f;

#if ENABLE_INPUT_SYSTEM
        // Intensidad de carrera del control, subida por los golpes a A.
        private static float gamepadRunAmount;

        // Hasta cuándo (tiempo sin escala) la carrera no empieza a bajar.
        private static float runHoldUntil = -100f;

        // Cuadro en que se actualizó por última vez la carrera del control: se actualiza una sola vez por
        // cuadro aunque varios scripts lean Run o RunAmount.
        private static int runUpdateFrame = -1;

        // Última vez que la palanca izquierda estuvo empujada.
        private static float lastStickMovingTime;
#endif

        /// <summary>Movimiento deseado: X = izquierda/derecha, Y = atrás/adelante. Magnitud máxima 1.</summary>
        /// <remarks>
        /// Teclas W A S D o palanca izquierda del control. Con la palanca, la magnitud es 0 o 1
        /// (la rapidez la decide RunAmount), no proporcional a cuánto se empuja.
        /// </remarks>
        public static Vector2 Move
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Vector2 move = Vector2.zero;

                Keyboard keyboard = Keyboard.current;
                if (keyboard != null)
                {
                    move.x += Axis(keyboard.dKey.isPressed, keyboard.aKey.isPressed);
                    move.y += Axis(keyboard.wKey.isPressed, keyboard.sKey.isPressed);
                }

                Gamepad gamepad = Gamepad.current;
                if (gamepad != null)
                {
                    Vector2 stick = gamepad.leftStick.ReadValue();
                    if (stick.magnitude >= StickWalkMin)
                    {
                        move += stick.normalized;
                    }
                }

                return Vector2.ClampMagnitude(move, 1f);
#elif ENABLE_LEGACY_INPUT_MANAGER
                Vector2 raw = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
                return Vector2.ClampMagnitude(raw, 1f);
#else
                return Vector2.zero;
#endif
            }
        }

        /// <summary>
        /// Giro de cámara por mouse en este cuadro (aproximadamente en píxeles).
        /// La cámara solo debe usarlo mientras el cursor está capturado.
        /// </summary>
        public static Vector2 MouseLook
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Mouse mouse = Mouse.current;
                return mouse == null ? Vector2.zero : mouse.delta.ReadValue();
#elif ENABLE_LEGACY_INPUT_MANAGER
                return new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * LegacyMouseScale;
#else
                return Vector2.zero;
#endif
            }
        }

        /// <summary>
        /// Giro de cámara por flechas del teclado o palanca derecha del control, en este cuadro.
        /// Ya viene multiplicado por el tiempo del cuadro, así que se suma tal cual al giro del mouse.
        /// </summary>
        public static Vector2 AnalogLook
        {
            get
            {
                Vector2 look = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                if (keyboard != null)
                {
                    Vector2 keys = new Vector2(
                        Axis(keyboard.rightArrowKey.isPressed, keyboard.leftArrowKey.isPressed),
                        Axis(keyboard.upArrowKey.isPressed, keyboard.downArrowKey.isPressed));
                    look += keys * KeyboardLookPixelsPerSecond * Time.deltaTime;
                }

                Gamepad gamepad = Gamepad.current;
                if (gamepad != null)
                {
                    look += gamepad.rightStick.ReadValue() * GamepadLookPixelsPerSecond * Time.deltaTime;
                }
#elif ENABLE_LEGACY_INPUT_MANAGER
                Vector2 keys = new Vector2(
                    Axis(Input.GetKey(KeyCode.RightArrow), Input.GetKey(KeyCode.LeftArrow)),
                    Axis(Input.GetKey(KeyCode.UpArrow), Input.GetKey(KeyCode.DownArrow)));
                look += keys * KeyboardLookPixelsPerSecond * Time.deltaTime;
#endif
                return look;
            }
        }

        /// <summary>
        /// Intensidad de carrera de 0 (caminar) a 1 (correr a tope). Teclado: mantener Shift izquierdo da 1.
        /// Control: cada golpe al botón A (X en PlayStation, el de abajo) mientras se empuja la palanca sube la
        /// intensidad un poco; si se deja de golpear, baja sola hasta caminar. Mientras más rápido se golpea,
        /// más rápido se corre. Saltar mientras se corre mantiene la carrera un rato (RunJumpHoldSeconds).
        /// Al soltar la palanca la carrera se corta; cambiar de dirección de golpe, aunque la palanca cruce el
        /// centro un instante, no la corta.
        /// Hay que leerla en todos los cuadros para no perder golpes.
        /// </summary>
        public static float RunAmount
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                UpdateGamepadRun();

                Keyboard keyboard = Keyboard.current;
                bool keyboardRun = keyboard != null && keyboard.leftShiftKey.isPressed;
                return keyboardRun ? 1f : gamepadRunAmount;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKey(KeyCode.LeftShift) ? 1f : 0f;
#else
                return 0f;
#endif
            }
        }

        /// <summary>Verdadero mientras se corre de verdad (la intensidad de carrera pasa de la mitad).</summary>
        public static bool Run
        {
            get { return RunAmount >= RunThreshold; }
        }

        /// <summary>
        /// Verdadero solo en el cuadro en que se presiona saltar: Espacio, o el botón de la izquierda del control
        /// (X en Xbox, Cuadrado en PlayStation).
        /// </summary>
        public static bool JumpPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                Gamepad gamepad = Gamepad.current;
                bool keyboardJump = keyboard != null && keyboard.spaceKey.wasPressedThisFrame;
                bool gamepadJump = gamepad != null && gamepad.buttonWest.wasPressedThisFrame;
                return keyboardJump || gamepadJump;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKeyDown(KeyCode.Space);
#else
                return false;
#endif
            }
        }

        /// <summary>
        /// Verdadero solo en el cuadro en que se presiona agacharse (un toque agacha y otro levanta): tecla C, o
        /// el botón de la derecha del control (B en Xbox, Círculo en PlayStation).
        /// </summary>
        public static bool CrouchPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                Gamepad gamepad = Gamepad.current;
                bool keyboardCrouch = keyboard != null && keyboard.cKey.wasPressedThisFrame;
                bool gamepadCrouch = gamepad != null && gamepad.buttonEast.wasPressedThisFrame;
                return keyboardCrouch || gamepadCrouch;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKeyDown(KeyCode.C);
#else
                return false;
#endif
            }
        }

        /// <summary>
        /// Verdadero solo en el cuadro en que se presiona cambiar de cámara (cerca / lejos): tecla V, o el botón
        /// Select / View del control (el pequeño de la izquierda, en el centro).
        /// </summary>
        public static bool CameraTogglePressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                Gamepad gamepad = Gamepad.current;
                bool keyboardToggle = keyboard != null && keyboard.vKey.wasPressedThisFrame;
                bool gamepadToggle = gamepad != null && gamepad.selectButton.wasPressedThisFrame;
                return keyboardToggle || gamepadToggle;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKeyDown(KeyCode.V);
#else
                return false;
#endif
            }
        }

        /// <summary>Verdadero solo en el cuadro en que se presiona Escape (liberar el mouse).</summary>
        public static bool ReleaseCursorPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                return keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKeyDown(KeyCode.Escape);
#else
                return false;
#endif
            }
        }

        /// <summary>Verdadero solo en el cuadro en que se hace clic izquierdo (volver a capturar el mouse).</summary>
        public static bool PrimaryClickPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Mouse mouse = Mouse.current;
                return mouse != null && mouse.leftButton.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetMouseButtonDown(0);
#else
                return false;
#endif
            }
        }

#if ENABLE_INPUT_SYSTEM
        /// <summary>
        /// Actualiza la intensidad de carrera del control una sola vez por cuadro: sube con cada golpe a A
        /// (solo si se está empujando la palanca), se mantiene mientras dure la pausa (tras un golpe o un
        /// salto corriendo), baja sola después, y se corta al soltar la palanca por más de
        /// StickRunReleaseGrace segundos.
        /// </summary>
        private static void UpdateGamepadRun()
        {
            if (runUpdateFrame == Time.frameCount)
            {
                return;
            }

            runUpdateFrame = Time.frameCount;

            Gamepad gamepad = Gamepad.current;
            if (gamepad == null)
            {
                gamepadRunAmount = 0f;
                return;
            }

            float now = Time.unscaledTime;
            bool stickMoving = gamepad.leftStick.ReadValue().magnitude >= StickWalkMin;
            if (stickMoving)
            {
                lastStickMovingTime = now;
            }

            if (stickMoving && gamepad.buttonSouth.wasPressedThisFrame)
            {
                gamepadRunAmount = Mathf.Min(1f, gamepadRunAmount + RunTapGain);
                runHoldUntil = Mathf.Max(runHoldUntil, now + RunTapHoldSeconds);
            }

            // Saltar corriendo: se suelta A para saltar, y la carrera debe aguantar durante el salto.
            if (stickMoving && gamepadRunAmount >= RunThreshold && gamepad.buttonWest.wasPressedThisFrame)
            {
                runHoldUntil = Mathf.Max(runHoldUntil, now + RunJumpHoldSeconds);
            }

            if (now > runHoldUntil)
            {
                gamepadRunAmount = Mathf.Max(0f, gamepadRunAmount - RunDecayPerSecond * Time.unscaledDeltaTime);
            }

            if (!stickMoving && now - lastStickMovingTime > StickRunReleaseGrace)
            {
                gamepadRunAmount = 0f;
            }
        }
#endif

        private static float Axis(bool positive, bool negative)
        {
            return (positive ? 1f : 0f) - (negative ? 1f : 0f);
        }
    }
}
