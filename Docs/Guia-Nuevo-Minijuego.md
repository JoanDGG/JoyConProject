# Guia: crear un minijuego nuevo

Esta guia explica como esta montado el minijuego de tenis y como repetir esa receta en un
minijuego nuevo: controles por movimiento (Joy-Con o ZapBox), interfaz que se adapta a cualquier
pantalla, polish (sonido, efectos, vibracion) y arte intercambiable con temas.

> Resumen en una linea: **duplica el prefab `Tennis Match`, cambia la logica por la de tu juego,
> conecta tus eventos al script de polish y deja que los temas y el canvas responsivo hagan el resto.**

---

## 1. Como esta organizado el proyecto

| Carpeta | Que contiene |
|---|---|
| `Assets/Scripts/Controllers`   | Capa de mandos independiente del dispositivo: `MotionDevice`, `ControllerHub`, Joy-Con, ZapBox y mandos simulados (teclado/gamepad). |
| `Assets/Scripts/JoyCon`        | Brazo virtual (`JoyConCylinderMover`), ventana de sincronizacion (`JoyConSyncWindow`). |
| `Assets/Scripts/Players`       | Jugadores: `PlayerRoster`, `MinigamePlayers`, `PlayerRig`, sala de espera (`PlayerLobby`) y camaras (`MinigameCameraRig`). |
| `Assets/Scripts/Minigames`     | Base comun (`MinigameBehaviour`, `MinigameStartMenu`, `MinigameDefinition`, `MinigameCatalogue`, `SceneFlow`) y el tenis. El menu principal esta en `Scripts/UI/MainMenu.cs`. |
| `Assets/Scripts/Polish`        | Sonido, efectos, HUD animado, vibracion, sacudida de camara, ajustes de pausa. |
| `Assets/Scripts/UI`            | Interfaz responsiva: `ResponsiveCanvas`, `SafeAreaPanel`, `CameraAspectFitter`. |
| `Assets/Scripts/Theme`         | Temas: `GameTheme`, componentes `Themed*`, **Tools > Theme Studio**. |
| `Assets/Themes`                | Los temas (`Default Theme`, `Ejemplo Noche`...). |
| `Native/ZapBoxBLE`             | Codigo C++ del plugin Bluetooth de ZapBox (solo hace falta tocarlo para cambiar el plugin). |

El prefab de referencia es `Assets/Prefabs/Minigames/Tennis/Tennis Match.prefab`. Su raiz lleva:

- `TennisMinigame`: las reglas (hereda de `MinigameBehaviour`).
- `TennisStartMenu`: menu, pausa, resultados y apertura de la ventana de sincronizacion. Es una
  version minima de **`MinigameStartMenu`** (generico, sirve para cualquier minijuego).
- `TennisPolishDirector`: hereda de **`MinigamePolishDirector`** (generico: musica, anuncios, pausa,
  resultado, vibracion) y añade los momentos del tenis (golpes, botes, red, puntos, rallies).
- `ThemeScope` + `TennisThemeTarget`: aplican el tema activo antes de que nada arranque.
  `TennisThemeTarget` hereda de **`MinigameThemeTarget`** (musica, publico, SFX y paleta) y añade las pancartas.
- `JoyConInputSource`: el estado del mando para `IMinigameContext.Controller`.

Las piezas genericas (`MinigameStartMenu`, `MinigamePolishDirector`, `MinigameThemeTarget`) funcionan
tal cual con cualquier `MinigameBehaviour`; las versiones `Tennis*` solo añaden lo propio del tenis.

Debajo esta `MainCanvas` (con `ResponsiveCanvas`) con los paneles de espera, juego, pausa,
resultados y la ventana de sincronizacion.

---

## 2. Lista rapida

- [ ] Prefab nuevo a partir de `Tennis Match` (o una escena nueva con el mismo esquema).
- [ ] Clase de reglas que hereda de `MinigameBehaviour` y **publica eventos** (golpe, punto, fin...).
- [ ] Controles leidos a traves de `ControllerHub` / `JoyConCylinderMover`, nunca del paquete de Switch.
- [ ] Canvas con `ResponsiveCanvas`, paneles con `SafeAreaPanel`, textos con auto-size.
- [ ] Probado en 16:9, 21:9, 4:3 y vertical (1080x1920).
- [ ] `MinigameStartMenu` con los textos de tu juego.
- [ ] Multijugador: `MinigamePlayers` (jugadores, mandos, equipos, camaras) + `MinigameCameraRig` + prefab con `PlayerRig`.
- [ ] Si se puede jugar solo o en grupo con el `First Person Player`: *Offer Player Count* en `MinigameStartMenu` + `FirstPersonPlayer` en tu clase de reglas (seccion 4, "Opcion 1 o mas jugadores").
- [ ] Un director de polish (subclase de `MinigamePolishDirector`) que reacciona a los eventos (sonido + efecto + HUD + vibracion por cada accion).
- [ ] Efectos respetan `GameFeelSettings.EffectsEnabled`; vibracion respeta `SupportsRumble`.
- [ ] `ThemeScope` en la raiz, `ThemedText` en los textos, claves del tema para su arte y audio.
- [ ] `MinigameDefinition` con escena, imagen y descripcion, en el `MinigameCatalogue` y en Build Settings (seccion 8).
- [ ] Prueba final (seccion 9).

---

## 3. Crear el prefab y la logica

1. Duplica `Tennis Match.prefab` (Ctrl+D) en `Assets/Prefabs/Minigames/<TuJuego>/` y renombralo.
   Asi heredas el canvas responsivo, la ventana de sincronizacion, la pausa con sus ajustes,
   los paneles y el sistema de temas ya conectados.
2. Crea `Assets/Scripts/Minigames/<TuJuego>Minigame.cs`:

```csharp
public sealed class BolosMinigame : MinigameBehaviour
{
    // Eventos para el polish: el juego solo avisa, no reproduce sonidos ni efectos.
    public event System.Action<Vector3, float> BallThrown;   // posicion, fuerza
    public event System.Action<int> PinsKnocked;             // cuantos bolos

    protected override void OnBegin(IMinigameContext context) { /* reiniciar estado */ }

    protected override void OnTick(IMinigameContext context, float deltaTime)
    {
        // Reglas. Puntuar con context.AddScore(n). Terminar con Finish(score, "mensaje").
    }
}
```

3. Separa siempre **reglas** y **polish**: las reglas lanzan eventos (`PlayerHitBall`,
   `PointScored`...) y el director de polish decide como se ve y suena. Asi el diseño del juego y el
   acabado se pueden ajustar por separado, y los temas cambian el arte sin tocar las reglas.
4. **Cuentale al menu como es tu juego** sobrescribiendo lo que necesites de `MinigameBehaviour`
   (todo es opcional):

| Miembro | Para que | Por defecto |
|---|---|---|
| `PointsToWin`                                       | `{0}` en "Como jugar" y el anuncio "Primero a N puntos"   | 0 (sin objetivo) |
| `HasOpponent`, `OpponentScore`                      | Marcador "3 — 2" y Victoria/Derrota/Empate                | Sin rival: "¡Fin de la partida!" + "N puntos" |
| `PlayerScore(context)`                              | Puntos del jugador                                        | `context.Score` |
| `Outcome(context)`                                  | Decidir tu el resultado                                   | Compara puntuaciones |
| `OnPrimaryButton()`                                 | Boton A durante la partida (sacar, lanzar...)             | Nada |
| `IsClockPaused`                                     | Parar el reloj (p. ej. entre puntos)                      | `false` |
| `SetHudVisible`, `ResetForMenu`, `PrepareForMenus`  | Mostrar/ocultar HUD, dejar todo listo para otra partida   | Nada |
| `FirstPersonPlayer`                                 | Rig del jugador 1 que se copia para los demas (opcion 1 o mas jugadores) | `null` (sin opcion) |
| `PlayerBodyTemplate`                                | Objeto cuya forma y material copian los cuerpos de los jugadores | `null` (capsula de 1.8 m) |
| `TryGetSpawnPose(i, ...)`                           | Donde empieza el jugador `i` (desde 1)                    | En fila junto al jugador 1 |
| `ConfigureCopiedRig(rig, i)`                        | Retoques a la copia del jugador `i` recien creada         | Nada |
| `SetMultiplayerMode(bool)`                          | El menu cambio entre 1 jugador y varios                   | Nada |

5. **Cambia los componentes del tenis por los genericos sin perder las referencias.** En la raiz del
   prefab duplicado, abre el menu ⋮ del Inspector > **Debug**. En cada componente, arrastra el script
   nuevo al campo *Script*: `TennisStartMenu` → `MinigameStartMenu`, `TennisPolishDirector` →
   `MinigamePolishDirector` (o tu subclase), `TennisThemeTarget` → `MinigameThemeTarget`. Los paneles,
   textos y sonidos ya asignados se conservan. Vuelve a **Normal**, quita `TennisMinigame` (y los
   objetos del tenis: pista, pelota, rival) y añade tu clase de reglas.
6. En `MinigameStartMenu` cambia los textos (*Menu Title*, *How To Play Text*, textos del resultado).
   En `MinigamePolishDirector` asigna *Score/Timer/Status Label* para que el HUD los anime.

---

## 4. Controles por movimiento

- Pide el mando de cada mano con `ControllerHub.GetDevice(leftHand)`. Devuelve un `MotionDevice`
  (Joy-Con, ZapBox o futuros mandos) con giroscopio (°/s), acelerometro (g), botones por posicion
  (`MotionButton.Up/Down/Left/Right/Plus/Minus`), stick y vibracion opcional.
- Para un brazo/objeto que sigue la mano usa `JoyConCylinderMover` (fusion de sensores, modelo de
  brazo, calibracion). Sus ajustes por eje ya estan afinados en `JoyConLeft/Right.prefab`.
- Los botones se nombran por **posicion**, asi una accion funciona igual en Joy-Con y ZapBox:

| `MotionButton` | Joy-Con derecho | Joy-Con izquierdo | ZapBox |
|---|---|---|---|
| Right           | A      | Flecha derecha     | A |
| Down            | B      | Flecha abajo       | B |
| Up              | X      | Flecha arriba      | Gatillo |
| Left            | Y      | Flecha izquierda   | Grip |
| Plus / Minus    | + / −  | + / −              | Menu |

- **Vibracion:** comprueba `device.SupportsRumble` (ZapBox no vibra) y da tambien una señal visual
  o sonora, para que nadie pierda informacion sin vibracion.
- **Ventana de sincronizacion:** `JoyConSyncWindow` conecta, calibra y asigna manos (en ZapBox: pulsar
  A en el mando derecho). abrela al empezar y cuando un mando se desconecte, como hace
  `TennisStartMenu`.
- No uses `UnityEngine.InputSystem.Switch` fuera de `JoyConDevice.cs`: asi el juego funciona con
  cualquier mando que se añada despues.
- **Lecturas seguras:** los sticks de Joy-Con y ZapBox nunca devuelven NaN ni pasan de 1
  (`MotionDevice.SafeStick`). `SwitchReplyReportFilter` (se instala solo) descarta las respuestas del
  Joy-Con a cada vibracion: el paquete de Switch las escribia como si fueran botones y sticks, y durante
  un frame el stick derecho marcaba "todo a la derecha".
- **Escala del giroscopio por mando:** cada Joy-Con/ZapBox mide el giro un poco distinto. Si la
  mano virtual gira menos o mas que la real: en Play, menu ⋮ del `JoyConCylinderMover` de esa mano >
  *Gyro scale: reset 360° test*, gira el mando **una vuelta exacta** plano sobre la mesa y pulsa
  *Gyro scale: save from 360° test*. El valor se guarda para ese mando (por numero de serie) en
  `Resources/ControllerTuning` y lo sigue aunque cambie de mano. El readout de depuracion muestra la
  escala en uso y los *Top-speed hits* (golpes mas rapidos que el limite del giroscopio, ~2000 °/s).
- **ZapBox:** con `logScanStatus` activo, la consola indica la latencia de cada mando al conectar
  (lo mejor que da Windows: 15 ms y ~67 paquetes/s). El escaneo Bluetooth se pausa con los dos mandos conectados.
  **Durante la partida** (`PlayerRoster.InMatch`) se desconectan los ZapBox que nadie usa y se deja de
  buscar: comparten la radio Bluetooth y retrasaban a los Joy-Con. Vuelven al terminar la partida.
- **Cambiar de mandos sin reiniciar:** el juego empieza siempre en modo automatico. Si hay Joy-Con y
  ZapBox conectados a la vez, basta con **pulsar un boton en los mandos que quieras usar** y el juego
  cambia a ellos (la ventana de sincronizacion lo recuerda con un aviso). La eleccion ya no se guarda
  entre partidas.
- **Aviso de mando desalineado:** `ControllerAlignmentWarning` (lo añade `MinigameStartMenu`, opcion
  *Alignment Warnings*) muestra un aviso si un mando lleva ~1.5 s girado mas de 70° respecto al frente
  (al reves o muy de lado). Mientras se deje quieto, el mando se reajusta solo y el aviso confirma y
  desaparece. Los angulos, tiempos y textos se ajustan en el componente.
- **Opciones del menu de espera:** un menu de inicio puede sobrescribir `UpdateMenuOptions()` (leer un
  boton y cambiar una opcion) y `MenuOptionsText` (la linea que la explica), como hace
  `TennisStartMenu` con la mano de la raqueta. Solo se leen con los mandos listos.
- **Opciones de jugadores:** `UpdatePlayerOptions()` y `PlayerOptionsText` funcionan igual pero se leen
  siempre, tambien con la ventana de sincronizacion o la sala de espera abiertas (las dos muestran
  la linea). Sirven para cambiar quien juega con `MinigamePlayers.Reconfigure(mandos, min, max)`: el
  menu cambia solo entre ventana de sincronizacion y sala de espera.
- **Opcion 1 o mas jugadores (cualquier minijuego en primera persona).** Activa *Offer Player Count* en
  `MinigameStartMenu` y sobrescribe `FirstPersonPlayer` en tu clase de reglas (el rig del jugador 1).
  En el menu de espera, Arriba (flecha arriba del Joy-Con izquierdo o X del derecho) cambia entre
  **1 jugador** (par de mandos) y **2 o mas** (un mando cada uno, hasta *Max Players Together*,
  pantalla dividida). Con varios se abre la sala de espera: cada uno pulsa un boton en su mando.
  Lo que monta el menu al iniciar:
  - Los jugadores 2 y siguientes son copias del `First Person Player` (sin segundo `AudioListener`,
    camara sin la etiqueta *MainCamera*), colocados donde diga `TryGetSpawnPose`.
  - Cada jugador tiene un cuerpo (*Player Body*: copia de `PlayerBodyTemplate` o una capsula) teñido
    de su color, que ven los demas; su propia camara solo ve la sombra (*Player Bodies*). Con personajes
    (`PlayerAvatar`, ver "Personajes de los jugadores") el cuerpo es el personaje.
  - Con varios jugadores, la carcasa de los mandos ("Body") toma el color de cada jugador (Jugador 1
    rojo, Jugador 2 azul); con 1 jugador vuelven los colores normales del Joy-Con.
  - `PlayerRig`, `MinigamePlayers` y `MinigameCameraRig` (Jugador 1 en la mitad derecha con *Player One
    On Right*). Si el prefab ya tiene su propio `MinigamePlayers`, se usa el tuyo.
  - **1 jugador con un solo mando** (*Offer Solo One Controller*, activado de serie): el boton de
    jugadores pasa por 1 (par de mandos) → **1 · un mando** → 2 o mas. Se juega contra la maquina con un
    mando: su stick mueve y el mismo mando juega (en tenis, la raqueta va en la mano que lo sostiene y
    la otra mano se oculta). Se entra por la sala de espera, como en multijugador. Tu minijuego lo ve
    como `PlayerMode.Solo` con `PlayerRoster.Setup == ControllerSetup.Single`.
  - **Solo con un mando, sin par de mandos** (*Offer Solo Pair* apagado, como en el tenis de la build de
    Telcel): el boton de jugadores pasa por 1 (un mando, con el nombre de *Solo Name*) → 2 → 2 vs 2.
  - La eleccion se guarda entre partidas. Tu juego se entera con `SetMultiplayerMode(bool)`, o con
    `SetPlayerMode(PlayerMode)` si quieres distinguir *Solo*, *Multiplayer* y *Teams*.
  - **Modo por equipos** (*Offer Team Mode*): añade una tercera opcion al ciclo, "2 contra 2" (con
    *Players Per Team* = 2). Hay dos equipos y en la sala de espera cada jugador cambia de equipo con
    *Team Button* (Izquierda: Y / flecha izquierda por defecto, porque Arriba ya cambia el numero de
    jugadores). *Team Mode Min Players* son los jugadores necesarios para empezar (4 = equipos
    completos). Tu juego recibe `PlayerMode.Teams` y lee el equipo de cada uno con
    `PlayerRoster.GetTeam(i)` o `MinigamePlayers.TeamName/TeamColor`. En la pantalla de resultados los
    puntos de un equipo son la suma de los de sus jugadores, asi que da cada punto a un solo jugador
    del equipo (no a todos). El tenis lo trae activado: el equipo del jugador 1 juega en el lado
    cercano, los compañeros se reparten el ancho de la pista en carriles (*Team Lane Overlap* en
    `TennisMinigame` dice cuanto pueden invadir el del compañero), el saque alterna lados y rota entre
    los jugadores de cada equipo, y cada punto se apunta al ultimo del equipo que golpeo.
  Las piezas estan en `PlayerRigBuilder` por si quieres montarlo a mano: `EnsureRig`, `CopyRig`,
  `CreateBody`, `SetTinted` y `StickWithDeadzone` (stick con zona muerta y a prueba de lecturas malas,
  para mover a cada jugador con el mando que tenga). Si duplicas `Tennis Match` y cambias el menu a
  `MinigameStartMenu`, la opcion viene activada: sobrescribe `FirstPersonPlayer` o desactivala (si no,
  avisa en la consola y no aparece).
- **Menu de espera por secciones** (`MinigameStartMenu` > *Menu Sections*): en vez de lineas de texto, una
  fila de tarjetas: "Como jugar" (pasos cortos: *How To Play Card Text*, o el que da el minijuego) y una por
  opcion (jugadores, y en tenis rival y raqueta) con su valor en grande y el boton para cambiarlo. La
  tarjeta salta al cambiar. El texto de abajo solo dice como empezar. Tu menu puede añadir tarjetas
  sobrescribiendo `CollectMenuSections`.
- **Despues de la partida**: la pantalla de resultado vuelve sola al menu de espera (o a la sala) tras
  *Result Auto Return Seconds* (10 de serie; 0 = solo al pulsar). Sin nadie jugando, tras el tiempo de
  inactividad (del catalogo, o *Idle Seconds Override*) va al menu principal (*Idle Return To Main Menu*)
  o a la pantalla de titulo.
- **Recentrado del mando**: mientras el mando esta quieto, su giro se corrige poco a poco hacia delante
  para quitar la deriva (siempre, de serie). Si alguna vez quieres que quien juega de lado no vuelva al
  centro, baja *Yaw Recenter Max Angle* en `JoyConCylinderMover` (p. ej. 30: solo corrige desvios
  pequeños) y sube *Warn Angle* en `ControllerAlignmentWarning` (p. ej. 125).
- **Calibrar con el mando tumbado**: si la calibracion termina con el mando lejos de la postura de juego
  (punta hacia delante y botones arriba, como boca arriba en la mesa; mas de *Absolute Tilt Above*, 45
  grados), por ejemplo boca abajo en la mesa o de pie, el mando virtual empieza con esa inclinacion real en vez de tomarla como
  "recto". Asi, al cogerlo, los ejes no salen cambiados ni invertidos. Hacia donde apuntaba en la mesa lo
  corrige el recentrado. *Held Gravity Axis* es la gravedad en la postura de juego (vacio = automatico: +Z en el
  Joy-Con izquierdo, -Z en el derecho; si un mando no cuadra, copia su "Raw accel" del modo debug); 180 en *Absolute
  Tilt Above* vuelve al comportamiento anterior.
- **Sala de espera por secciones** (`PlayerLobby` > *Sectioned Footer*): bajo los asientos, las pistas
  (equipo, ZapBox) y las opciones del menu (jugadores, rival, raqueta) salen en tarjetas, y
  debajo una sola linea para empezar. Si no hay ningun mando conectado aparece primero una tarjeta de aviso
  ("Sin mandos"). Los textos cortos de cada tarjeta estan en la seccion *Sections* del componente.
  Como unirse y como salir no son tarjetas: van en una linea pequeña y tenue al pie de cada asiento (vacio:
  como unirse con dos mandos; ocupado: *Leave Hint*), con la opacidad de *Seat Hint Opacity*.
- **Dificultad con color y emoji**: cada nivel de `TennisMinigame` > *Difficulty Levels* tiene *Icon* (un
  emoji del set EmojiOne de TextMesh Pro) y *Color*. Vacios, se eligen por su puesto en la lista: de verde
  y 😊 (facil) a rojo y 😎 (experto). Con *Color Difficulty Card* (`TennisStartMenu`, activado) toda la
  tarjeta "Rival" toma ese color y su texto se pone negro o blanco segun lo claro que sea
  (`PlayerLobby.ReadableOn`); cualquier tarjeta puede hacerlo pasando *tint* a `MenuSection`. Sin ella,
  el nombre sale en su color (`Tennis.DifficultyLabel`).
- **Mandos que se llenan al calibrar**: en el centro de cada asiento de la sala, un dibujo de cada mando del jugador se
  llena de abajo arriba con su calibracion (en su color; verde y un salto al terminar). Si se mueve, el
  dibujo tiembla y se vacia, porque la calibracion vuelve a empezar. Los dibujos son *Left/Right
  Controller Icon* del menu (`MinigameStartMenu`; el tenis usa los mismos Joy-Con de la ventana de
  sincronizacion); sin ellos sale una forma redondeada. Ya calibrado, el dibujo
  tambien tiembla al mover el mando (mas de *Identify Motion Threshold*, 90 grados por segundo de serie),
  para que cada uno vea cual es el suyo. El temblor viene de `JoyConCylinderMover.IsCalibrationShaken` e
  `IsBeingMoved`, y el estado de cada mano de `PlayerRig.HandState`.
- **Publico en las gradas:** `StadiumCrowdRenderer` (carpeta `Polish`) dibuja gradas, carteles y publico
  en todas las camaras (pantalla dividida incluida). Para que el publico no tape a los jugadores, cada
  seccion se eleva con *Local Position Y* = H y el cartel va del suelo a H (*Banner Height* H, *Banner
  Bottom* −H, *Banner Front Offset* 0.5); *Solid Stands* rellena las gradas hasta el suelo. En la escena
  `Tennis`, H = 1.8 (la altura de los jugadores).
  **Logo grande sobre la grada:** en cada seccion, *Show Top Banner* pone un cartel grande encima de la
  ultima fila, sobre un tablero con dos postes. Arrastra tu logo a *Top Banner Image* (PNG con
  transparencia: se ve el tablero detras; en la textura activa *Alpha Is Transparency* y *Wrap Mode*
  = *Clamp*). El ancho sale de las proporciones de la imagen (*Top Banner Height*, 2 m por defecto) y
  nunca pasa del ancho de la grada. *Lift*, *Back Offset* y *Tilt* lo suben, lo alejan y lo inclinan
  hacia la pista; con la grada seleccionada se ve su contorno amarillo en la escena. En el tenis viene
  activado en la *Grada central*; un tema lo cambia con la clave `TopBanner` (o `TopBanner/N`).
- **Tenis: 1 o 2 jugadores.** Usa la opcion de arriba: el jugador 2 aparece al otro lado de la red y el
  rival de la maquina se esconde. La raqueta va en la mano del mando de cada uno, el saque se alterna
  en cada punto (solo saca quien tiene el saque) y la regla de la red cuenta para los dos. Ojo: el
  `First Person Player` tiene eventos en los botones que llaman al tenis (A → `HandleServeButtonPressed`,
  X → `ResetForMenu`); en 2 jugadores el saque se ignora por ahi (decide `OnPrimaryButton(jugador)`) y
  `ResetForMenu` no hace nada durante la partida. Cada jugador se mueve a los lados con el stick de su
  mando (en 1 jugador lo mueve el stick del Joy-Con izquierdo; en 2 el partido lo apaga con
  `JoyConCylinderMover.StickMovesTarget` y mueve a cada uno en `TennisMinigame.MoveVersusPlayers`).
  *Log Versus Movement* escribe en la consola cada vez que un stick mueve a un jugador (diagnostico).
- **Tenis: mano de la raqueta.** En el menu de espera, la flecha derecha del Joy-Con izquierdo (A en el
  ZapBox izquierdo) cambia entre mano derecha, mano izquierda y las dos. Se guarda entre partidas. Con
  la izquierda se crea sola una *Left Racket Contact Point* espejo de la derecha (o asigna la tuya en
  `TennisMinigame > Left Racket Point`).

### Mandos simulados (desarrollo sin Joy-Con)

En el Editor y en las builds *Development*, el teclado y los gamepads (Xbox, PlayStation...) hacen de
pares de Joy-Con. Dan las mismas lecturas de giroscopio y acelerometro que un Joy-Con real, asi que el
minijuego no necesita nada especial: funcionan la calibracion, el brazo virtual, los golpes, el
multijugador y las camaras. Un par se conecta al pulsar cualquiera de sus teclas; **F1** muestra todas
las teclas en pantalla.

| Teclado y raton | Que hace |
|---|---|
| **1-8 / Tab**                                           | Elegir que par controla el teclado (4 pares por defecto: una persona puede unir 4 jugadores). |
| **0**                                                   | Desconectar el par elegido (para probar la reconexion). Cualquier tecla suya lo vuelve a conectar. |
| WASD · T G F H · Q                                      | Mano izquierda: stick · flechas · boton − |
| Flechas · Espacio/L = A · K = B · I = X · J = Y · Esc/P | Mano derecha: stick · botones · boton + |
| Mover el raton                                          | La mano derecha apunta hacia el cursor (con **Shift**, la izquierda): centro de la pantalla = reposo, bordes = 65° a los lados y 45° arriba/abajo. Moverlo rapido es un golpe. |
| Clic izquierdo / derecho                                | Golpe de derecha / de reves. Rueda: girar el mando sobre si mismo. |
| **E** / **R**                                           | Golpe de derecha / reves automatico. **C**: volver a la posicion de reposo. |

**Gamepad:** cada uno es un par (mitad izquierda = mano izquierda). Sticks para moverse, **LB/RB + stick**
para apuntar, **LT/RT** golpe (con LB/RB, reves), A confirma, B atras, Start (+), Select (−), L3/R3 reposo.

- En modo automatico, pulsar una tecla cambia a los mandos simulados y pulsar un boton de un Joy-Con
  vuelve a ellos, igual que entre Joy-Con y ZapBox.
- Ajustes en `Resources/SimulatedControllerSettings` (crealo con *Assets > Create > Controllers >
  Simulated Controller Settings*; sin el se usan los valores por defecto): *Mouse Mode* (**Point At
  Cursor**, el de por defecto, o **Drag**: arrastrar con clic derecho para apuntar y con el izquierdo
  para golpear), angulos y sensibilidad del raton, numero de pares del teclado, golpe automatico,
  activarlos en builds, ocultar el panel.
- Su giroscopio no tiene deriva, asi que la mano no aplica las correcciones de deriva de los Joy-Con
  reales (`MotionDevice.HasDriftFreeGyro`): sigue al raton sin retraso ni "arrastre" hacia el centro.
- Limites: no simulan sacudidas (aceleracion lineal) ni vibracion. Para "sentir" el juego hace falta
  probar con mandos reales antes de darlo por terminado.

### Varios jugadores y camaras

Sin nada mas, un minijuego es **1 jugador con 2 mandos** (como el tenis). Para cambiarlo, añade
**`MinigamePlayers`** a la raiz (junto a `MinigameStartMenu`) y, para las camaras, **`MinigameCameraRig`**.

| Ajuste de `MinigamePlayers` | Que hace |
|---|---|
| *Controllers*                               | **Pair**: cada jugador usa 2 mandos (uno por mano). **Single**: 1 mando por jugador. |
| *Min / Max Players*                         | Cuantos pueden jugar (hasta 8). *Max* = 1 es un juego de un jugador. |
| *Teams*                                     | Equipos (1 = cada uno por su cuenta). Los jugadores se reparten al unirse. |
| *Player One Rig*                            | El rig que ya esta en la escena para el jugador 1 (p. ej. `First Person Player`). |
| *Player Rig Prefab*                         | Se crea uno por cada jugador mas (o para todos si *Player One Rig* esta vacio). |
| *Spawn Points*                              | Donde aparece cada jugador (si faltan, se colocan en fila). |
| *One / Two / Three / Four Or More Players*  | La camara segun cuantos jueguen (ver abajo). |

**Rig de jugador (`PlayerRig`):** va en la raiz del prefab de cada jugador, con sus manos
(`JoyConCylinderMover`) como hijos. *View Target* es lo que encuadran las camaras compartidas;
*Own Camera* es opcional (camara en primera persona del jugador, para pantalla completa y pantalla
dividida); *Player Color Renderers* se tiñen con el color del jugador.

**Camaras (`MinigameCameraRig`, con Cinemachine):**

- *Turn Based*: pantalla completa sobre el jugador activo (su *Own Camera* si la tiene, si no una
  camara que lo sigue). Con 1 jugador es la pantalla completa normal. El juego pasa el turno con
  `players.NextTurn()`; la camara hace la transicion sola.
- *Shared Screen*: una camara que se acerca y se aleja para que todos quepan. Usa el angulo de la
  camara principal de la escena: colocala como quieras que se vea.
- *Split Screen*: una vista por jugador (2 = mitades, 3-4 = cuartos; con 3, el cuarto libre muestra
  la vista compartida). Con mas de 4 jugadores pasa a vista por equipos (o compartida).
- *Split By Team*: una vista por equipo, cada una encuadrando a su equipo.
- En pantalla dividida, cada vista muestra el nombre de su jugador en su color (*Show Player Names*),
  y la consola escribe que camara y que rig van en cada parte de la pantalla.
- *Player One On Right* (o `cameras.PlayerOneOnRight = true` en codigo) da la vista de la derecha al
  Jugador 1 y la de la izquierda al Jugador 2 (como suelen sentarse). Las tarjetas de la sala de
  espera siguen el mismo orden y cada una dice "Tu pantalla: izquierda/derecha".
- **Cuerpo del jugador:** en `PlayerRig`, *Hidden From Own Camera* (o `SetHiddenFromOwnCamera`) son
  los renderers del cuerpo: los demas jugadores lo ven, pero su propia camara solo ve su sombra
  (primera persona sin estorbos). Ponlos tambien en *Player Color Renderers* para teñirlos.
- La pantalla dividida usa las capas `Camera P1`...`Camera P4`; se crean solas al abrir el proyecto
  (o con **Tools > Minigames > Add Split-Screen Camera Layers**).
- `cameras.ViewportOf(jugador)` y `cameras.CameraOf(jugador)` dicen donde se ve cada jugador (para
  colocar su HUD o calcular direcciones).

**Unirse (sala de espera):** con *Max Players* > 1 (o *Single* con un jugador) el menu muestra una
sala de espera en lugar de la ventana de sincronizacion:

- Pulsar un boton en un mando libre une a un jugador. Con *Pair*, el segundo mando completa al
  jugador al que le falta esa mano (Joy-Con: su propia mano; ZapBox: A en el mando de la mano derecha).
- `PlayerRoster.TeamButton` (Arriba por defecto; el modo por equipos del menu usa Izquierda) cambia de
  equipo. Mantener + o − un momento hace salir.
- El jugador 1 pulsa A para empezar cuando todos estan listos. Los jugadores se mantienen entre partidas.
- Si un mando se desconecta en mitad de la partida, se pausa y la sala muestra quien falta.
- Para dibujar la sala dentro del menu de espera, asigna un *Lobby Area* en `MinigameStartMenu`;
  si no, ocupa la pantalla.

**En el codigo del minijuego:**

```csharp
MinigamePlayers players = GetComponent<MinigamePlayers>();
for (int i = 0; i < players.PlayerCount; i++)
{
    Player player = PlayerRoster.Get(i);        // .Left, .Right, .Primary, .Team, .Color, .Name
    if (player.ConfirmPressed) { /* A de ese jugador */ }
    PlayerRig rig = players.RigOf(i);           // su objeto en la escena
}
context.AddScore(jugador, puntos);              // puntos por jugador; el resultado muestra la clasificacion
```

- `OnPrimaryButton(int jugador)` recibe la A de cada jugador durante la partida.
- Las manos de cada rig leen solas el mando de su jugador (`JoyConCylinderMover.PlayerIndex`).
- **ZapBox:** con varios jugadores el plugin conecta hasta 8 mandos. Mientras la sala esta abierta
  busca tantos como plazas haya; durante la partida deja de buscar (buscar retrasa a los conectados).

**Probarlo:** en una escena vacia, **Tools > Minigames > Create Party Test** crea un minijuego de
prueba (capsulas que recogen monedas: stick para moverse, A para impulsarse) con 4 jugadores de 1
mando cada uno. Cambia en su `MinigamePlayers` el numero de jugadores, *Pair/Single*, los equipos y
las camaras para ver cada combinacion.

#### Tenis: moverse adelante y atras, y dificultad

- **Adelante y atras** (`TennisMinigame` > *Forward Back Movement*): arriba/abajo en el stick acerca o
  aleja al jugador de la red, hasta *Forward Reach* metros hacia delante y *Back Reach* hacia atras desde
  su linea, a *Forward Back Speed* de la velocidad lateral. Con *Back To Line Between Points* todos
  vuelven caminando a su linea entre puntos, asi cada saque empieza igual. Desactivalo para volver al
  movimiento solo lateral.
- **Dificultad** (solo contra la maquina): en el menu de espera, abajo (flecha abajo del Joy-Con
  izquierdo o B del derecho) cambia el nivel (`TennisStartMenu` > *Difficulty Button*) y se guarda. Cada
  nivel de *Difficulty Levels* tiene: *Speed* (rapidez del rival), *Reaction* (cuanto tarda en reaccionar),
  *Anticipation* (corre a donde ira la bola), *Aim* (apunta lejos de ti), *Pace* (bolas mas rapidas y
  planas), *Variety* (cortas, largas y algun globo) y *Mistakes* (sus fallos).
- **Para que sea justo**, en cualquier nivel: sus golpes buenos siempre pasan la red y botan dentro
  (*AI Line Margin* metros dentro de las lineas), y nunca manda la bola mas lejos de lo que llegas
  corriendo a *Fair Reach* de tu velocidad. Si vas perdiendo por *Catch Up Gap* puntos, afloja
  (*Catch Up Ease*).
- **Ayuda al golpear** (`TennisMinigame` > *Shot Assist (players)*): mira donde caeria tu golpe y lo
  lleva dentro de la pista (*Shot Assist*: 0 = sin ayuda, 1 = siempre dentro), al menos *Assist Line
  Margin* metros dentro de las lineas, conservando la direccion que elegiste (un golpe a la izquierda
  sigue yendo a la izquierda). *Assist Over Net* sube el arco para que pase la red; *Player Shot Speed
  Range* hace que los toques flojos lleguen al otro lado y los golpes salvajes no salgan volando; contra
  la maquina, *Aim Away From Rival* lo empuja un poco hacia el lado libre. *Hit Area Forgiveness* agranda
  las zonas de golpe de la raqueta para conectar mas facil. *Assist In Versus* aplica la misma ayuda a
  todos en multijugador.
- **Cuando se acaba el tiempo** (`TennisMinigame` > *Time Up Rule*): *End Now* termina al llegar a 0;
  *Finish Point* (de serie) deja jugar el punto en juego (o el siguiente, si nadie estaba jugando uno) y
  termina al anotarse; *Sudden Death If Tied* solo sigue si van empatados, y el siguiente punto decide. Se
  anuncia con *Last Point Text* / *Sudden Death Text* y el reloj muestra *Overtime Timer Text*. Para tu
  propio minijuego: sobrescribe `KeepPlayingAfterTime` en tu clase de reglas (devuelve true mientras deba
  seguir despues del tiempo).
- **Ventaja clara** (*Clear Lead*): con *Finish Point*, si al acabarse el tiempo un lado gana por esa
  diferencia o mas (3 de serie), la partida termina en el acto, sin punto extra.
- **Ayudas visuales** (`TennisPolishDirector`): *Ball Marker* pone un aro en la pista bajo la bola, mas
  ancho y suave cuanto mas alta va, y cerrado y solido cuando esta por botar (`TennisBallMarker`: tamaños,
  altura y color). *Move Hint* pone delante de cada jugador dos flechas y la palabra "STICK" en el suelo
  hasta que se ha movido unos metros (`TennisMoveHint` > *Learned Distance*); vuelven en cada partida.
  Ademas sale en la pantalla de cada jugador (*Move Hint On Screen*): una capsula con "STICK" y dos
  flechas, abajo en el centro de su vista (*Move Hint Screen Height*), asi se ve tambien en primera
  persona (`Hud.SetViewHint`). *Ground Hint* en `TennisMoveHint` quita la del suelo.
  Al empezar cada partida, *Intro Tips* enseña a cada jugador, en el centro de su vista, dos tarjetas
  animadas: un stick que se mueve a los lados ("Muevete") y el boton de camara pulsandose ("Camara"). Se
  van solas tras *Intro Tips Seconds* (5) y despues aparece la capsula "STICK" si aun no se ha movido
  (`Hud.ShowIntroTips`, que cualquier minijuego puede usar con sus propios `IntroTip`). Con *Intro Hide On Play*
  (activado) las tarjetas de cada jugador se van en cuanto empieza a jugar: al moverse *Intro Hide After
  Meters* (0.6) o al sacar. Como ya enseñan el stick y la camara, la capsula "STICK" en pantalla (*Move Hint
  On Screen*), las flechas en el suelo (*Ground Hint*) y la linea de camara de la esquina (*Camera Hint*)
  vienen apagadas; se pueden volver a encender. "Ultimo punto" y
  "Punto de oro" salen en el color *Primary* de la paleta (*Overtime In Primary*; apagado = *Accent*). Los
  demas textos de punto ("¡Punto!", "Punto rival", "Punto de partido", "+1") tambien, con *Point Texts In
  Primary* en el director (apagado = el color de quien anota; usa `PointTextColor` en tu minijuego), con
  contorno oscuro mas grueso y una sombra suave para leerse sobre la pista. Al terminar la partida
  `Hud.HideForResults()` limpia la pantalla; `HideTransient()` solo quita el contador de rally.

### Personajes de los jugadores

Cada jugador es un personaje (los del kit `ithappy`) que camina con su movimiento y sujeta los mandos
(o el movil del tema) con las manos. Su propia camara solo ve la sombra; los demas jugadores y las
camaras compartidas ven el personaje entero.

- **Que personaje lleva cada jugador:** `Assets/Resources/PlayerCharacters` (*Create > JoyCon Party >
  Player Characters*). *Characters* va en orden de jugador (Jugador 1 el primero; si hay menos
  personajes que jugadores, se repiten). *Show Characters* apagado = sin personajes (vuelve la capsula).
  Ahora mismo estan los dos de `ithappy/Creative_Characters_FREE/Saved_Characters`.
- **Personajes nuevos:** guardalos con el editor del kit (Tools del kit) y arrastralos a *Characters*.
  Tienen que ser *Humanoid* (Rig > Animation Type). Los scripts del kit que los mueven solos
  (`CharacterMover`, `MovePlayerInput`) se quitan al aparecer.
- **Animaciones:** todos usan `Assets/Animations/Characters/Player Character` (copia del controlador
  del kit con *IK Pass* activado, que necesitan las manos). Si haces otro controlador, activa *IK Pass*
  en su capa base y manten los parametros `Hor`, `Vert` (caminar de lado y adelante, -1..1) y `State`
  (0 caminar, 1 correr), o cambia sus nombres en el `PlayerCharacterDriver`.
- **Como funciona:** `PlayerAvatar` (en la raiz del `First Person Player`) crea el personaje del
  jugador al empezar; las copias de los jugadores 2 y siguientes cambian el del Jugador 1 por el suyo.
  `PlayerCharacterDriver` (en el personaje) lo coloca bajo la camara, lo escala para que sus ojos esten
  a la altura de la camara, lo hace caminar segun lo que se mueve el jugador y lleva cada mano a su
  mando con IK. La mano sin mando (un mando por jugador) sigue la animacion.
- **Ajustar el agarre:** añade `PlayerCharacterDriver` al prefab del personaje y cambia *Grip Point*
  (donde se cierra la mano sobre el mando, en metros), *Left/Right Grip Turn* (girar la mano),
  *Finger Curl* y *Elbow Hint*. Puedes probar los valores en Play y copiarlos.
- **El antebrazo del mando** ("Arm") solo lo ve la camara del propio jugador (*First Person Only Parts*
  en `PlayerAvatar`); los demas ven el brazo del personaje.
- Con personaje, *Player Bodies* del menu ya no crea la capsula.
- `PlayerAvatar.SetCharacter(prefab)` cambia el personaje de un rig desde codigo (base para una
  futura pantalla de personalizacion).
- **Personajes que no son jugadores** (el rival de la IA del tenis): `CharacterStandIn` en el objeto que
  hace de persona (la capsula). La capsula sigue jugando pero no se dibuja; el personaje la sigue
  (camina de lado al moverse), mira la pelota (*Look At*) y lleva en la mano derecha el modelo del tema
  `Hands/Model` (el movil del cliente; sin tema, la mano va vacia). *Character Index* elige el
  personaje de `PlayerCharacters` (1 = el segundo, distinto del Jugador 1). El juego llama a
  `WindUp` (0..1, prepara el golpe) y `Swing()` (golpea). *Contact Point* se mueve a la punta del
  objeto de la mano, y el rival del tenis alinea ese punto (no su cuerpo) con la pelota.

#### Camisetas

Cada personaje lleva una camiseta disenada con un `ShirtDesign` (*Create > JoyCon Party > Shirt
Design*; hay ejemplos en `Assets/Art/Shirts`):

- **Colores:** *Base Color* y *Pattern Color*. *Player Color* cambia uno de ellos (o el del numero) por
  el color del jugador, para distinguirlos en multijugador.
- **Patron:** *Solid*, rayas horizontales o verticales, cuadros, diagonales o *Texture* (una imagen que
  se repite; ponle *Wrap Mode: Repeat*). *Pattern Scale* = rayas o cuadros por metro (la camiseta mide
  unos 0.5 m); *Stripe Width* = grosor de cada raya. Con *Tint Pattern Texture* la imagen es una
  mascara (claro = color del patron); sin el, se ven sus propios colores.
- **Numero:** en la espalda (y en el pecho con *Number On Chest*). *Player Number* pone 1, 2, 3...
  segun el jugador. La fuente es *Number Font* en `PlayerCharacters` (vacio = la de TextMesh Pro).
- **Logos:** *Chest Logo* (pecho: izquierda, centro o derecha) y *Back Logo* (arriba en la espalda).
  Usa imagenes con transparencia. Si los dejas vacios, *Chest/Back Logo Theme Key* toma un sprite del
  tema (`UI/Logo`, `UI/LogoWide`: el logo del cliente).
- **Quien lleva cual:** en `Resources/PlayerCharacters`, *Shirts* va en orden de jugador; *Team Shirts*
  (una por equipo) se usa en partidas por equipos. `PlayerAvatar.SetShirt` y
  `CharacterStandIn.SetShirt` (o *Shirt Override*) la cambian para un rig o para el rival.
- Cambiar un `ShirtDesign` en Play actualiza las camisetas al momento.
- **Como funciona:** los modelos del kit no tienen UVs para estampar (usan una paleta de colores), asi
  que `CharacterShirt` copia la malla de la camiseta (las partes de *Shirt Parts*, p. ej. `Outerwear`)
  guardando la posicion de cada vertice en pose T, y el shader *JoyConParty/Character Shirt* dibuja el
  patron, el numero y los logos con ella. Los modelos necesitan *Read/Write* activado en su importacion
  (ya esta en los del kit; activalo en modelos nuevos).

#### Vista en primera o tercera persona

`PlayerCameraView` (en el `First Person Player`) deja a cada jugador elegir su vista: **Y** en el
Joy-Con (*Grip* en ZapBox; *Toggle Button*) cambia entre primera persona y tercera persona (detras y
encima de su personaje). Solo cambia la camara de ese jugador; los demas siguen con la suya y todos
ven a todos. Funciona durante la partida (no en menus ni en la sala, donde Y cambia de equipo), y se
recuerda por numero de jugador. En el editor, **V** cambia la vista del Jugador 1.

- La camara y las manos no se mueven: solo cambia desde donde se dibuja, asi que los golpes y los
  mandos funcionan igual en las dos vistas.
- En tercera persona la camara ve el cuerpo del jugador y el brazo de su personaje (no el antebrazo
  del mando). *Distance*, *Height*, *Side Offset* y *Look Ahead* ajustan el encuadre; *Avoid Walls*
  la acerca si algo se interpone.
- *Default View* elige la vista inicial; `SetView`/`ToggleView` la cambian desde codigo y
  `PlayerCameraView.ViewChanged` avisa del cambio.
- **Publico transparente:** en tercera persona, los espectadores que tocan la camara o que estan entre
  ella y el jugador se disuelven con un patron de puntos (dithering), para que nunca tapen la vista.
  *See Through Crowd* lo activa; *Crowd Fade Distance* (x = oculto mas cerca, y = visible mas lejos) y
  *Crowd Fade Radius* (el ancho del circulo libre alrededor del jugador, 1.5 m de serie; mas alto = circulo mas
  grande) lo ajustan, en `PlayerCameraView` del prefab `First Person Player`. Antes de dibujar cada camara,
  `PlayerCameraView` le pasa al shader *Crowd/Instanced Spectator* donde esta; las demas camaras (la de
  primera persona, las compartidas) lo ven normal.
- **Tu personaje transparente:** en tercera persona, si tu propio personaje tapa la pelota (como en el
  boxeo de los juegos de deporte con mando de movimiento), se vuelve semitransparente con dithering, solo
  en tu vista: los demas te siguen viendo normal. En `PlayerCameraView`, *See Through Self* lo activa,
  *Self See Through* dice cuanto (0 = solido, 1 = invisible), *Self Radius* el grosor del cuerpo y
  *Self Fade Time* lo rapido del cambio. Sirve para cualquier cosa que lleve un `SeeThroughTarget` (el
  tenis se lo pone a su pelota solo); añadelo a lo que el jugador nunca deba perder de vista. El
  personaje usa el shader *JoyConParty/Character See-Through* (igual que *Standard*, mas el dithering)
  y la camiseta *Character Shirt*; `PlayerAvatar` hace el cambio de shader por su cuenta.

#### Personaliza tu personaje (menu principal)

En el menu principal, **Y** (en el Joy-Con derecho o el teclado; arriba en el Joy-Con izquierdo, el
boton superior del gamepad o el boton *Personaje* arriba a la derecha) abre la pantalla de
personalizacion (`CharacterCustomizer`). Cada jugador (*Jugador 1, 2...*) elige:

- **Partes del personaje:** cara, peinado, sombrero, lentes, accesorio, modelo de camiseta, pantalon,
  guantes y zapatos. Algunas se pueden quitar (*Ninguno*).
- **Camiseta:** un *Diseno* de partida (los de *Shirts*), el *Estilo* (original del modelo, liso, rayas,
  cuadros, diagonales o una imagen), el tamano del estampado, los colores, el numero (o ninguno), el
  numero en el pecho y los logos del pecho y la espalda.
- *Aleatorio* lo sortea todo, *Restablecer* vuelve al personaje que da `PlayerCharacters` y *Listo* cierra.

Controles: arriba/abajo eligen la linea, izquierda/derecha la cambian, A acepta, B o X vuelven (Esc o
Retroceso en el teclado). Con el raton, las flechas `<` `>` cambian el valor y arrastrar el personaje
lo gira. La vista previa gira sola, y se voltea hacia la espalda o se acerca a la cara segun lo que se
este cambiando.

- **Se guarda solo** (PlayerPrefs, por numero de jugador) en cuanto cambias algo, y se usa en todos los
  minijuegos: `PlayerAvatar` pone las partes elegidas sobre el personaje del jugador y su camiseta. Los
  jugadores sin personaje propio usan el de `PlayerCharacters`, como antes.
- **En partidas por equipos** se usa la camiseta del equipo (*Team Shirts*), para distinguirlos; activa
  *Custom Shirts In Teams* para que cada uno lleve la suya.
- **Que se puede elegir** se define en `Resources/PlayerCharacters`, seccion *Customization*:
  - *Part Slots*: cada parte con su nombre en el menu (*Label*), el nombre de la parte en el personaje
    (*Part*, p. ej. `Hairstyle`), si se puede quitar (*Allow None*) y sus modelos (*Variants*: los
    `.fbx` de `Creative_Characters_FREE/Meshes`). Para agregar modelos del kit, arrastralos a la
    lista de su parte.
  - *Shirt Colors*: la paleta, con el nombre que se muestra.
  - *Pattern Textures*: imagenes que se repiten (ponles *Wrap Mode: Repeat*; lo claro toma el color del
    estampado). Aqui van las texturas que descargues.
  - *Logo Options*: logos para el pecho y la espalda: una imagen, o una clave de sprite del tema
    (`UI/Logo`, `UI/LogoWide`).
  - *Customizable Players* (cuantos jugadores pueden guardar el suyo) y *Allow Customization*.
- **Aspecto de la pantalla:** se construye sola sobre el canvas del menu; sus colores y textos estan en el
  componente `CharacterCustomizer` (en el objeto del `MainMenu`). Pon tu propio boton en *Open Button*
  si no quieres el de la esquina. *Offer Customization* en `MainMenu` la desactiva.
- Desde codigo: `CharacterLooks.Get/Save/Clear(jugador)` leen y guardan el personaje de un jugador;
  `CharacterLooks.Changed` avisa de cambios.
- **Ocultar opciones (p. ej. por marca):** en `Resources/PlayerCharacters` > *Customizer Options* cada
  opcion del menu tiene su casilla (jugador, diseños, estilo, tamaño del estampado, colores, numero,
  logos del pecho y la espalda, botones Aleatorio y Restablecer), y cada parte de *Part Slots* tiene
  *Show*. Una opcion oculta no sale en el menu y **siempre** vale lo que da el personaje o la camiseta por
  defecto, tambien en personajes guardados antes de ocultarla y al usar Aleatorio o un diseño. Por
  ejemplo, quita *Chest Logo* y *Back Logo* para que todos lleven el logo de la camiseta de la marca.
- **El boton para abrirla** (el que se hace solo, arriba a la derecha) es una pastilla redondeada en el
  color *Accent* del tema, con la tecla **Y** en un circulo, *Personalizar* y una linea pequeña debajo
  (*Open Button Text*, *Open Button Subtitle*, *Open Button Key*). La tecla sigue al mando conectado:
  *Grip* con un ZapBox (*Gatillo* si esta en la mano izquierda), *Arriba* con un Joy-Con izquierdo solo y
  la tecla del mando simulado; con una palabra el circulo se vuelve una pastilla. Respira y le pasa un brillo cada pocos
  segundos para que se note; *Open Button Attention* = 0 lo deja quieto y *Open Button Color* cambia el color.

#### Telefono en la mano (o lo que se sostenga)

Los jugadores eligen tambien el modelo y el color de lo que sostienen (hoy el telefono de la marca). Se
define en `Resources/PlayerCharacters` > *Held Device*:

- *Held Devices*: una entrada por modelo, con su nombre (*Google Pixel*), su *Prefab* (vacio = el
  `Hands/Model` del tema, asi un cambio de tema lo sigue cambiando), los *Color Materials* (los
  materiales del modelo que cambian con el color, p. ej. la tapa trasera) y sus *Colors*.
- Cada color tiene nombre, *Swatch* (el cuadrito del menu) y, opcional, un *Material* propio. Sin
  material, se tiñe una copia del material original con el color del *Swatch*. El primero es el de
  quien no ha elegido (y el del rival de la maquina).
- Un modelo nuevo se hace como el del tema: arriba hacia +Y, pantalla hacia +Z, centrado y de 1 unidad de
  largo (*Tools > Theme > Brand Kit* prepara telefonos asi). Pon en *Color Materials* todos los materiales
  que usen sus colores.
- Se ve en la mano en todos los minijuegos (`ThemedHandModel`, en primera y tercera persona). En el menu,
  al elegir *Modelo* o *Color* la vista previa muestra el telefono girando en lugar del personaje.
  *Aleatorio* tambien sortea el color. *Customizer Options > Held Device* oculta la seccion.
- Desde codigo: `HeldDevices.ModelFor(jugador, modeloDelTema)` y `HeldDevices.Paint(modelo, jugador)`.

---

## 5. Interfaz para cualquier pantalla

El canvas se adapta solo a pantallas horizontales y verticales:

- **`ResponsiveCanvas`** (en `MainCanvas`): pone el `CanvasScaler` en modo *Expand* con referencia
  1920x1080 (horizontal) o 1080x1920 (vertical). Todo lo que quepa en esa zona se ve siempre entero,
  en 16:9, 21:9, 16:10, 4:3, tablets y moviles. Ademas guarda **dos posiciones** (horizontal y
  vertical) para cada elemento de su lista.
- **`SafeAreaPanel`** (en cada panel a pantalla completa): evita muescas y esquinas redondeadas de moviles.
- **`CameraAspectFitter`** (en la camara): en pantallas estrechas abre el campo de vision para que
  no se corte la escena 3D (con un limite para evitar efecto ojo de pez). Cambia el FOV en
  *Design Vertical Fov*, no en la camara.

### Como maquetar

1. Abre el prefab (doble clic) para editar en **Prefab Mode**. Los cambios hechos sobre la instancia
   de la escena pueden perderse.
2. En el **Game view**, crea dos resoluciones fijas: `1920x1080` y `1080x1920` (menu de resolucion > +).
3. Con 1920x1080 coloca todo. Cambia a 1080x1920 y recoloca lo que no quepa. El componente recuerda
   cada orientacion por separado. Tambien puedes usar los botones **Previsualizar horizontal/vertical**
   del inspector de `ResponsiveCanvas`.
4. Para que un elemento tenga posicion propia en vertical, seleccionalo y pulsa
   **Añadir los RectTransform seleccionados** en `ResponsiveCanvas`.
5. Reglas que ahorran trabajo:
   - Barras y franjas: anclalas a los bordes y estiralas (sirven en ambas orientaciones sin lista).
   - Textos: activa **Auto Size** (maximo = tamaño de diseño, minimo ≈ la mitad).
   - Tarjetas o ventanas de tamaño fijo: en vertical basta con bajar su escala (p. ej. 0.9).
   - Los efectos que mueven etiquetas deben releer su posicion en `ResponsiveCanvas.LayoutChanged`
     (ver `MinigameHud.RefreshLayout`).
6. Prueba tambien 2560x1080 (ultrapanoramico) y 1024x768 (4:3). En el PC, la ventana del juego se
   puede redimensionar (Player Settings > *Resizable Window*) para enseñarlo en vivo.

---

## 6. La receta de polish

Cada accion importante del jugador deberia tener **4 respuestas** a la vez. En el tenis, un golpe:

| Capa | Ejemplo en tenis | Donde esta |
|---|---|---|
| Sonido             | Golpe con tono segun la fuerza, variacion de tono aleatoria  | `MinigameAudio.PlayHit` |
| Efecto visual      | Chispas, estela, marca de bote                               | `MinigameVfx` |
| Camara / pantalla  | Sacudida pequeña, golpe de FOV, destello                     | `CameraShake`, `MinigameHud.Flash` |
| Mando              | Vibracion corta proporcional a la fuerza                     | `MinigamePolishDirector.HitFeedback` |

Las cuatro capas de un golpe salen de **una sola llamada**: `HitFeedback(contacto, direccion, fuerza)`.

Ademas:

- **Musica** de menu y de partida con fundido cruzado; en pausa se baja y se amortigua (filtro de paso bajo).
- **Publico/ambiente** que reacciona: se calla en la jugada, aplaude los puntos, crece en las jugadas largas.
- **HUD vivo:** el marcador "salta" al puntuar, la cuenta atras se pone roja los ultimos segundos,
  anuncios grandes ("¡PUNTO!", "MATCH POINT").
- **Transiciones** con `UIPanelFader.SetVisible(panel, true/false)` y animaciones con `Ease.Tween`
  en tiempo *unscaled* (siguen funcionando en pausa).
- **Ajustes del jugador:** todo efecto visual comprueba `GameFeelSettings.EffectsEnabled`; el audio
  pasa por `AudioListener` (boton de silenciar en la pausa).
- **Sacudida de camara** solo en el render (`CameraShake`): nunca mueve la camara real, asi no se
  acumula desvio.

### Tu director de polish

`MinigamePolishDirector` ya hace todo lo del menu sin escribir codigo: musica de menu/partida,
anuncio de inicio, pausa amortiguada, aplausos o confeti al terminar (segun `Outcome`), vibracion al
sincronizar, cuenta atras roja y HUD animado. Para los momentos de **tu** juego, hereda de el:

```csharp
[RequireComponent(typeof(BolosMinigame))]
public sealed class BolosPolishDirector : MinigamePolishDirector
{
    private BolosMinigame Bolos => GetComponent<BolosMinigame>();

    protected override void OnEnable()
    {
        base.OnEnable();   // imprescindible: conecta los eventos del menu
        Bolos.BallThrown += HandleThrow;
        Bolos.PinsKnocked += HandlePins;
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        Bolos.BallThrown -= HandleThrow;
        Bolos.PinsKnocked -= HandlePins;
    }

    private void HandleThrow(Vector3 position, float power) =>
        HitFeedback(position, Vector3.forward, power);              // sonido + chispas + camara + vibracion

    private void HandlePins(int pins)
    {
        if (pins == 10) PointFeedback(true, big: true, "¡STRIKE!");  // marcador, destello, publico, anuncio
        else if (pins > 0) PointFeedback(true, callout: $"{pins} bolos");
    }
}
```

Ayudas disponibles (protegidas): `HitFeedback`, `PointFeedback`, `Celebrate`, `Confetti`, `Shake`,
`Rumble`, `RumbleBoth`, y los sistemas `Audio`, `Vfx`, `Hud` (`Hud.Callout`, `Hud.Flash`,
`Hud.SetRally` para contadores de combo; su texto se cambia en *Rally Counter Format*). Para cambiar
el comportamiento del menu, sobrescribe `OnMatchStarted`, `OnMatchEnded`, `OnPaused`, `OnResumed`,
`OnReturnedToMenu` u `OnControllersSynced` (llama a `base.` para conservar lo de serie).
Recuerda llamar a `base.Update()` si sobrescribes `Update`. `TennisPolishDirector` es el ejemplo completo.

**Textos y efectos en el mundo.** `WorldPopups.Show("+1", posicion, color, tamaño, duracion, subtitulo)`
saca un texto en el mundo que aparece con rebote, sube, se balancea y se desvanece, mirando a todas las
camaras (pantalla dividida y tercera persona incluidas). Para iconos o marcadores propios, pon un
`WorldBillboard` en el objeto: mira a cada camara, crece con la distancia para leerse de lejos y puede
ocultarse en una camara (*Hidden From*), p. ej. la del propio jugador en primera persona. En el tenis,
`TennisPolishDirector` > *World Pop-ups* saca "+1" y el motivo (Fuera, Red...) donde acaba cada punto y una
palabra en los golpes fuertes (*Big Hit Words*; con *Big Hit On Screen* sale en la pantalla de quien golpea, visible tambien en primera persona, con `Hud.PopOnScreen`); *Show Hit Speed* pone tras cada golpe del jugador la velocidad de la bola, pequeña, en la esquina inferior izquierda (`Hud.CornerStat`; *Speed To Kmh* convierte la velocidad del juego en km/h, 6 de serie para que los golpes se lean rapidos); sale en el color de texto de la paleta (`Hud.LightColor`); *Camera Hint* pone en la esquina inferior derecha de la vista de cada jugador una linea tenue con el boton para cambiar de camara y la vista actual ("Y  Camara · 1ª persona"), que salta al cambiarla y sube sola por encima del logo de marca de la esquina cuando lo hay (`MinigameHud` > *Corner Logo*, o el "Brand Logo (HUD)" del Brand Kit) (`Hud.SetViewChip`; el boton lo da `PlayerCameraView.ToggleButtonLabel`); y `TennisServeIndicator` marca quien saca con una flecha
y "¡SACA!" sobre su cabeza y un aro en sus pies, de su color, ademas de una vibracion en su mano.

**Temporizador.** `MinigameHud` > *Timer Badge* cambia el texto del tiempo por un circulo de colores: el
aro se vacia con el tiempo y pasa de turquesa a verde, amarillo, naranja y rojo, el numero salta cada
segundo, y en la cuenta atras final (*Countdown From*) solo muestra los segundos, late en rojo y tiembla.
Se monta solo sobre el *Timer Label*, asi que sigue su sitio en pantalla; el texto del label se oculta.
Para ponerlo en otro sitio, crea un objeto vacio en el canvas del HUD (con su `RectTransform`), colocalo y
dale el tamaño que quieras, y arrastralo a *Timer Anchor*: el circulo se centra en el y toma el tamaño de
su lado mas corto. Sin *Timer Badge*, el propio texto se mueve a ese sitio.

**Capsula del estado.** `MinigameHud` > *Status Capsule* pone una capsula redondeada detras de la linea de
estado (p. ej. "A para sacar"), del tamaño del texto mas *Status Capsule Padding*, en *Status Capsule
Color*; se desvanece con el texto y desaparece cuando no hay texto.

**Gradas transparentes.** En tercera persona, las gradas y sus carteles (`StadiumCrowdRenderer`, *See
Through Stands*) se difuminan con tramado igual que el publico cuando quedan entre la camara y tu
personaje. Los carteles con imagen de un tema no se difuminan.

Al terminar la partida, `MinigameHud.HideForResults` quita en un momento los mensajes que queden en pantalla
(como el de ultimo punto), para que no tapen el panel de resultados.

**Marcador.** `MinigameHud` > *Scoreboard* cambia el texto de puntos por un marcador: una fila por lado
con su color, su nombre, sus puntos en una caja (que salta al anotar) y una bola junto a quien saca. Se
pone en la esquina superior derecha del *Score Label*, o centrado en *Scoreboard Anchor*. Lo rellena el
director de cada minijuego (en tenis, `TennisPolishDirector`); en tu minijuego llama a
`Hud.UseScoreboard()` y a `SetRow`/`Update` cada frame.

---

## 7. Arte intercambiable: temas

Un **tema** (`GameTheme`) es un paquete de fuentes, colores, imagenes, texturas, audio y modelos
guardados con una **clave** (`Title`, `Accent`, `Music/Match`, `Banner/1`...). Los objetos de la
escena piden claves; si el tema no define una, se queda el recurso original. Un tema puede
**heredar** de otro (Tema base) y cambiar solo lo necesario.

### Para programadores: hacer un minijuego "tematizable"

1. Pon `ThemeScope` en la raiz del prefab (ya viene si duplicaste `Tennis Match`): aplica el tema a
   todo lo que hay debajo **antes** de que arranque cualquier otro script.
2. Componentes listos para usar:

| Componente | En que objeto | Que cambia |
|---|---|---|
| `ThemedText`          | Textos TextMeshPro                   | Fuente por rol (`Title`, `Body`, `Numbers`) y color opcional |
| `ThemedGraphic`       | Imagenes UI                          | Sprite y/o color (`UI/Panel`, `UI/Logo`...) |
| `ThemedRenderer`      | Objetos 3D                           | Textura y/o color sin tocar el material compartido |
| `ThemedModelSlot`     | Un punto vacio (mano, mascota...)    | Sustituye el modelo por el prefab del tema (en Play) |
| `ThemedHandModel`     | Cada mando del jugador               | Cambia el Joy-Con de la mano por el modelo del tema (`Hands/Model`, p. ej. un telefono), ajustado al mando |
| `ThemedLogo`          | Un contenedor UI                     | Muestra el logo del tema (`UI/Logo`, `UI/LogoWide`) sobre una placa; sin logo, muestra el texto de respaldo |
| `ThemedMainMenu`      | El `MainMenu`                        | Fondo (`Menu/Background`) y resaltados (`Menu/Highlight`) del titulo y el menu |
| `ThemedAudioSource`   | AudioSource                          | El clip (musica o ambiente propio) |

3. Musica, publico, efectos de sonido y paleta del polish ya los cubre **`MinigameThemeTarget`**
   (ponlo junto a `ThemeScope`). Para arte propio de tu juego que vive en scripts (pancartas, pieles
   de bolos...), hereda de el como `TennisThemeTarget`: declara tus claves con
   `[ThemeKey(ThemeKind.Texture)] public string ... = "Bolos/Pin";`, aplicalas en `ApplyExtras(theme)`
   y listalas en `ExtraKeys()` para que Theme Studio las encuentre.
4. Convencion de claves: `Title/Body/Numbers` (fuentes), `Accent/Primary/Text/Dark/Opponent/Panel`
   (colores), `Music/...`, `SFX/...`, `Crowd/...`, `Banner/N`, `UI/...`, `Player/...`. Las claves de
   un juego concreto pueden llevar prefijo: `Bolos/Pin`, `Bolos/Strike`.

### Para artistas: cambiar el arte sin programar (Tools > Theme Studio)

1. **Crear un tema:** pulsa *Duplicar* sobre `Default Theme`, o *Nuevo* (hereda del tema activo y
   empieza vacio). Se guarda en `Assets/Themes`.
2. **Fuentes:** pestaña *Tipografias*. Arrastra un `.ttf`/`.otf` a *Archivo de fuente*, elige la
   clave (`Title`, `Body`, `Numbers`) y pulsa *Crear fuente TextMeshPro y asignarla*. La fuente es
   dinamica: acentos, ñ y ¡¿ funcionan sin configurar nada.
3. **Colores, imagenes y texturas:** añade o edita entradas en su pestaña. Para las pancartas de
   las gradas del tenis: textura con clave `Banner` (todas) o `Banner/1`, `Banner/2`... (una por grada). El logo
   grande de arriba usa `TopBanner` o `TopBanner/N`.
4. **Musica y sonidos:** pestaña *Audio*. Varias pistas en una misma clave = se elige una al azar
   cada vez (ideal para golpes y aplausos).
5. **Modelos:** pestaña *Modelos*: un prefab por clave, para los `ThemedModelSlot` de la escena.
6. **Ver el resultado:** pestaña *Escena* > *Aplicar este tema a la escena / prefab abierto* (fuentes,
   colores, imagenes y texturas al momento, con Deshacer). Audio, pancartas y modelos se ven al dar a Play.
7. **Revisar:** *Revisar claves usadas* lista que claves pide la escena y cuales define el tema;
   *Añadir al tema las claves que faltan* crea las entradas vacias para rellenarlas.
8. **Activarlo:** *Usar como tema activo*. Es el tema con el que arranca el juego
   (`Assets/Resources/ThemeSettings`). En el inspector de cualquier componente `Themed*`, el boton ▾ junto
   a cada clave muestra las claves del tema activo.

> Prueba rapida: activa **Ejemplo Noche** y dale a Play. Cambian los colores de titulos y efectos;
> todo lo demas lo hereda de `Default Theme`.

### Marca de un cliente (Tools > Theme > Brand Kit)

Para vestir el juego con la marca de un cliente (p. ej. Telcel) sin tocar escenas a mano:

1. Pon sus logos en `Assets/Art/Brands/<Marca>/` (PNG con transparencia): uno **apilado** (dos filas)
   y uno **ancho** (una fila).
2. Abre **Tools > Theme > Brand Kit** y arrastra esa carpeta a *Brand folder*: rellena el nombre, los
   dos logos (el mas ancho y el mas alto) y lee los dos colores de la marca de los logos (*Primary* el
   oscuro, *Accent* el claro). Puedes corregirlos a mano.
3. *Phone model* viene con `[Free] Phone/phone1k`: su material de pantalla (nombre con "Screen")
   recibe el logo. Dejalo vacio para conservar los mandos.
4. Pulsa **Create / Update Brand Theme**. Crea en `<carpeta>/Generated`:
   - `<Marca> Board.png`: el logo ancho sobre blanco con franja de color, para las pancartas de las
     gradas. Se repite a lo largo de cada pancarta sin deformarse y se desplaza como un tablero LED
     (*Banner Scroll Meters Per Second* en `TennisThemeTarget`, 1.6 m/s; 0 = quieto, negativo = al otro lado).
     Solo se mueven las imagenes con *Wrap Mode: Repeat*; si no, la Consola avisa de cual se queda quieta.
   - `<Marca> Big Banner.png`: el logo apilado sobre un letrero blanco, para el logo grande de la
     *Grada central*.
   - `<Marca> Phone.prefab` (+ pantalla y material): el telefono con el logo encendido en la pantalla,
     girado y escalado a la convencion de modelos de mano (arriba +Y, pantalla +Z, centrado, 1 de largo).
   - El tema `Assets/Themes/<Marca>.asset` (hereda del tema base) con colores, logos, pancartas y el
     telefono, y lo deja como tema activo.
   - Con *Add brand slots*, los sitios que lo muestran (solo si faltan): logo grande en la pantalla de
     titulo (en lugar del nombre del juego), logo ancho en la cabecera del menu, logo en la esquina
     inferior derecha del marcador del tenis y `ThemedHandModel` en los dos mandos del
     `First Person Player`. Tambien con **Tools > Theme > Add Brand Slots**.
5. Dale a Play. Volver al aspecto normal: activa `Default Theme` en Theme Studio (los sitios de marca
   se esconden solos sin logo).

Ajustes despues:

- **Telefono en la mano:** en cada mando, `ThemedHandModel` > *Length Scale* (tamaño respecto al
  Joy-Con), *Offset*, *Roll* y *Flip Front* (si la pantalla mira hacia el otro lado). El golpe no
  cambia: la raqueta sigue golpeando desde el mismo punto.
- **Logos de la interfaz:** los objetos `Brand Logo`, `Brand Logo (Menu)` y `Brand Logo (HUD)` se
  mueven y escalan como cualquier imagen; *Plate Padding* es el margen de la placa blanca.
- Un modelo de otro telefono o producto sirve igual: arrastralo a *Phone model* y vuelve a pulsar
  el boton.

**Imagenes:** los sprites para UI deben importarse como *Sprite (2D and UI)*; las texturas de
pancartas como *Default* (proporcion de la pancarta ≈ 10:1 para que no se deformen).

---

## 8. Registrar el minijuego en el menu principal

El juego empieza en la escena `MainMenu`: una pantalla de titulo ("Toca para empezar": cualquier boton,
tecla, clic o toque) y despues un carrusel grande con el minijuego elegido en el centro (imagen, nombre,
jugadores, mandos y descripcion) y una tira con todos los minijuegos abajo.

**Primera vez:** **Tools > Minigames > Set Up Main Menu**. Crea lo que falte (se puede repetir sin
miedo): el catalogo `Assets/Resources/MinigameCatalogue.asset`, las definiciones del tenis y del Party
Test, la escena `Assets/Scenes/MainMenu.unity` y las *Build Settings* (menu principal primero, luego
cada minijuego del catalogo).
Si la escena no tiene interfaz, tambien la construye (ver *Personalizar la interfaz*).

**Para cada minijuego nuevo:**
1. **Assets > Create > Minigames > Definition** (o duplica una de `Assets/Scripts/Minigames/Definitions`).
   Rellena *Display Name*, *Description*, *Thumbnail* (16:9; sin imagen se usa el color de acento con
   el nombre), *Accent Color* (tambien tiñe el fondo del menu), *Scene*, jugadores min/max y *Controllers
   Text* ("Un mando por jugador"...). *Hidden* lo quita del menu mientras esta en obras.
   *Coming Soon* la muestra como "Proximamente": sale en el menu pero no se puede elegir y no
   necesita escena (sirve para enseñar juegos que aun no existen).
   **Build de un solo juego** (p. ej. solo Tenis para un cliente): marca *Hidden* en las demas
   definiciones; con un solo minijuego el menu oculta las flechas, el contador "1 / 1" y la tira de abajo.
2. Si el Inspector avisa de que la escena no esta en *Build Settings*, pulsa *Add to Build Settings*
   (o vuelve a ejecutar *Set Up Main Menu*). En el menu, un minijuego sin su escena sale con un aviso rojo.
3. Añade la definicion a la lista del catalogo (`MinigameCatalogue`), en el orden en que quieras verla.
   *Set Up Main Menu* añade al final las que tengan escena.

**Controles del menu principal:** en el titulo, cualquier boton. En el menu: stick o flechas del
mando izquierdo para elegir; A (mando derecho) o flecha abajo (mando izquierdo solo) para jugar; X (mando
derecho), B o Esc vuelven al titulo. Teclado: flechas o A/D, Enter o Espacio. Raton: clic para elegir y
otro clic para jugar; la rueda desplaza. Recuerda el ultimo minijuego elegido. Al volver de un minijuego
se salta el titulo (opcion *Title On Return*).

**Personalizar la interfaz:** todo esta en la escena y en dos prefabs, nada se genera por codigo salvo
las tarjetas de cada minijuego (copias de los prefabs).
- Escena `MainMenu` > *Main Menu* > *Main Menu Canvas*: *Background*, *Menu Screen* (titulo, mandos
  conectados, *Carousel*, contador, *Strip* > *Content*, ayuda de controles, mensaje sin minijuegos) y
  *Title Screen* (logo, lema, *Start Prompt* que parpadea, pista). Muevelos, cambia fuentes, colores o
  añade imagenes libremente.
- `Assets/Prefabs/UI/Main Menu/Minigame Card.prefab` (carrusel) y `Minigame Thumbnail.prefab` (tira):
  su `MinigameCardView` dice que texto, imagen y colores rellenar con cada minijuego. Todas sus referencias
  son opcionales; *Accent Graphics* toman el color de acento y *Dark Accent Graphics* una version oscura.
  *Selected Highlight* solo se ve en la tarjeta elegida y *Details* se apaga en las de los lados.
  *Corner Roundness* redondea las esquinas (fraccion del alto; 0 = rectas): la tarjeta recorta todo lo que
  tiene dentro con un `Mask`, y el marco de seleccion y el aviso se redondean a juego.
- El componente `MainMenu` tiene las referencias a todo eso y los ajustes del carrusel (separacion,
  escala y transparencia de los lados, velocidad), del fondo, del titulo y los sonidos opcionales.
- **Tools > Minigames > Build Main Menu UI**, con la interfaz ya creada, pregunta:
  - *Add Missing Parts*: añade lo que traen versiones nuevas (flechas, aviso de inactividad, circulos del
    fondo, animaciones de los elementos por nombre, destello y mascara de las tarjetas) y conserva tus
    cambios. *Set Up Main Menu* tambien lo hace.
  - *Rebuild*: vuelve a crear la interfaz de la escena y borra los cambios hechos en ella. Los prefabs
    existentes no se tocan: borralos antes para regenerarlos.
- La zona de la imagen de la tarjeta grande recorta con un `Mask` (con su `Image`), no con `RectMask2D`:
  `RectMask2D` solo recorta rectangulos rectos y corta mal las tarjetas inclinadas del carrusel.

**Animaciones (`UiMotion`):** añadelo a cualquier elemento de la interfaz (sirve tambien fuera del menu).
- *Entrance*: entra desde un desplazamiento, escala, giro y/o transparente, con retraso y curva (*Out
  Back* rebota un poco). Se reproduce al activarse y cuando aparece su pantalla.
- *Idle*: despues sigue flotando, balanceandose, respirando y/o parpadeando.
- *Punch*: un golpe elastico de escala desde codigo (`Punch(0.2f)`), p. ej. al pulsar.
- No lo pongas en algo que otro script mueve cada frame (las tarjetas o el *Content* de la tira), ni en
  la raiz de *Title Screen* / *Menu Screen* (el menu las escala al cambiar de pantalla).

El carrusel ya anima por codigo (ajustes en `MainMenu` > *Carousel*): las tarjetas de los lados bajan
en arco y se inclinan, la elegida respira y da un saltito al elegirla, al llegar al final rebota, las
miniaturas suben una tras otra al entrar, las flechas se apagan en los extremos y al jugar la tarjeta
crece y destella (*Flash* del prefab) mientras las demas se desvanecen. El fondo tiene circulos que
flotan y toma el color del minijuego.

**Volver solo al titulo:** en el catalogo, *Idle Seconds To Title* (90 s por defecto, 0 = nunca) e
*Idle Warning Seconds* (10 s de cuenta atras). Cuenta como actividad cualquier tecla, raton, toque,
boton o stick (mover un Joy-Con no cuenta, para que uno olvidado en la mesa no lo impida). Funciona en
el menu principal (aviso *Idle Warning* arriba) y en el menu de espera, la pantalla de resultados y la
pausa de cada minijuego (la cuenta atras sale en el boton *Menu principal*); nunca durante una partida.

**Volver al menu principal:** `MinigameStartMenu` (opcion *Offer Main Menu*) añade un boton en la
esquina superior izquierda en el menu de espera, la pantalla de resultados y la pausa. Tambien con
**Esc** o **manteniendo + o − 2 segundos** (no en pausa, donde + y − reanudan: ahi X vuelve al menu de
espera). En la sala de espera de varios jugadores, mantener + o − primero saca a ese jugador (1.2 s) y,
si sigue, vuelve al menu principal. Solo aparece si la escena `MainMenu` esta en *Build Settings*, asi
que una escena abierta suelta en el editor sigue funcionando como siempre.

Las escenas se cambian con `SceneFlow` (`LoadMinigame`, `ReturnToMainMenu`) con un fundido a negro.
El `MinigameDirector` (lista de minijuegos seguidos con prefabs) sigue ahi para un futuro modo fiesta;
sus campos estan en la seccion *Playlist* de la definicion.

---

## 9. Prueba final antes de enseñarlo

- [ ] Con mandos simulados (teclado o gamepad): jugar una partida completa; con 1-8/Tab, unir varios jugadores.
- [ ] Joy-Con: sincronizar, calibrar, jugar una partida completa, pausar, recalibrar.
- [ ] ZapBox: conectar, asignar manos con A, jugar (sin vibracion: ¿se entiende igual?).
- [ ] Desconectar un mando a mitad: el juego se pausa y abre la ventana de sincronizacion.
- [ ] Con Joy-Con y ZapBox conectados: pulsar un boton en los otros mandos cambia a ellos sin reiniciar.
- [ ] Girar un mando de espaldas unos segundos: sale el aviso; dejarlo quieto lo reajusta.
- [ ] Multijugador: unirse, cambiar de equipo, salir, empezar; probar cada camara con 1, 2, 3 y 4 jugadores.
- [ ] Desconectar el mando de un jugador en mitad de la partida: se pausa y la sala muestra quien falta.
- [ ] Silenciar sonido y efectos desde la pausa; deben recordarse al reiniciar.
- [ ] Game view en 1920x1080, 2560x1080, 1024x768 y 1080x1920: nada cortado ni superpuesto.
- [ ] Cambiar a otro tema y dar a Play: fuentes, colores y sonidos cambian sin errores en la consola.
- [ ] Build de Windows **x86_64** (el plugin de ZapBox es de 64 bits).

### En un PC nuevo (para jugar la build)

- Windows 10 (1803+) u 11 de 64 bits, Bluetooth 4.0+ con controlador actualizado.
- Joy-Con: emparejados en la configuracion de Bluetooth de Windows.
- ZapBox: **no** se emparejan; basta con pulsar un boton para despertarlos con el juego abierto.
- No hace falta instalar nada mas.

---

## 10. Problemas conocidos

- **La build no encuentra los ZapBox con Unity abierto:** el Editor los deja conectados entre sesiones de
  Play, y un ZapBox conectado deja de anunciarse, asi que la build no lo ve. Al compilar una build para
  Windows el Editor los suelta solo; si no, usa *Tools > ZapBox > Disconnect From Editor* (o cierra
  Unity). Al volver a Play se conectan otra vez al Editor, asi que no entres en Play con la build abierta.
- **La build no compila por scripts de `Editor` de un paquete con `.asmdef`:** dale a su carpeta `Editor`
  su propio `.asmdef` solo para Editor que haga referencia al del paquete (asi se hizo con el kit de
  personajes de ithappy).
- Si las pancartas tematizadas salen rosas en la build, añade `Unlit/Texture` en
  *Project Settings > Graphics > Always Included Shaders* (o asigna un material en
  *Banner Material Template* de `TennisThemeTarget`).
- Si un texto se ve cortado en vertical, añade su RectTransform a `ResponsiveCanvas` o activa *Auto Size*.
- Si al cambiar un componente por su version generica (seccion 3, paso 5) el campo *Script* no
  acepta el nuevo, comprueba que el Inspector esta en modo **Debug** y que el script compila.
