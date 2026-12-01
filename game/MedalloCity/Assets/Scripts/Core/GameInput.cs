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
        // caminata en cámara lenta con los pies patinando. Correr se hace aparte, con el
        // clic de la palanca (ver Run).
        private const float StickWalkMin = 0.3f;

        // Segundos que la palanca debe quedar suelta para que se deje de correr. Al invertir la
        // dirección de golpe la palanca pasa un instante por el centro, y eso no debe cortar la carrera.
        private const float StickRunReleaseGrace = 0.25f;

#if ENABLE_INPUT_SYSTEM
        // Verdadero desde que se hace clic en la palanca izquierda hasta que se suelta la palanca
        // o se vuelve a hacer clic.
        private static bool gamepadRunning;

        // Última vez que la palanca izquierda estuvo empujada.
        private static float lastStickMovingTime;
#endif

        /// <summary>Movimiento deseado: X = izquierda/derecha, Y = atrás/adelante. Magnitud máxima 1.</summary>
        /// <remarks>
        /// Teclas W A S D o palanca izquierda del control. Con la palanca, la magnitud es 0 o 1
        /// (la rapidez la decide Run), no proporcional a cuánto se empuja.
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
        /// Verdadero mientras se corre. Teclado: se mantiene Shift izquierdo. Control: un clic en la
        /// palanca izquierda (L3 en Xbox y PlayStation) mientras se empuja para moverse empieza a correr;
        /// se deja de correr al soltar la palanca o al hacer clic otra vez. Cambiar de dirección de golpe,
        /// aunque la palanca cruce el centro un instante, no corta la carrera.
        /// </summary>
        public static bool Run
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard keyboard = Keyboard.current;
                Gamepad gamepad = Gamepad.current;
                bool keyboardRun = keyboard != null && keyboard.leftShiftKey.isPressed;

                if (gamepad == null)
                {
                    gamepadRunning = false;
                }
                else
                {
                    bool stickMoving = gamepad.leftStick.ReadValue().magnitude >= StickWalkMin;
                    if (stickMoving)
                    {
                        lastStickMovingTime = Time.unscaledTime;
                        if (gamepad.leftStickButton.wasPressedThisFrame)
                        {
                            gamepadRunning = !gamepadRunning;
                        }
                    }
                    else if (Time.unscaledTime - lastStickMovingTime > StickRunReleaseGrace)
                    {
                        gamepadRunning = false;
                    }
                }

                return keyboardRun || gamepadRunning;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKey(KeyCode.LeftShift);
#else
                return false;
#endif
            }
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

        private static float Axis(bool positive, bool negative)
        {
            return (positive ? 1f : 0f) - (negative ? 1f : 0f);
        }
    }
}
