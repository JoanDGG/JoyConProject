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
| `Assets/Scripts/Controllers`   | Capa de mandos independiente del dispositivo: `MotionDevice`, `ControllerHub`, Joy-Con y ZapBox. |
| `Assets/Scripts/JoyCon`        | Brazo virtual (`JoyConCylinderMover`), ventana de sincronizacion (`JoyConSyncWindow`). |
| `Assets/Scripts/Players`       | Jugadores: `PlayerRoster`, `MinigamePlayers`, `PlayerRig`, sala de espera (`PlayerLobby`) y camaras (`MinigameCameraRig`). |
| `Assets/Scripts/Minigames`     | Base comun (`MinigameBehaviour`, `MinigameDirector`, `MinigameDefinition`) y el tenis. |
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
- [ ] Un director de polish (subclase de `MinigamePolishDirector`) que reacciona a los eventos (sonido + efecto + HUD + vibracion por cada accion).
- [ ] Efectos respetan `GameFeelSettings.EffectsEnabled`; vibracion respeta `SupportsRumble`.
- [ ] `ThemeScope` en la raiz, `ThemedText` en los textos, claves del tema para su arte y audio.
- [ ] `MinigameDefinition` creado y añadido a la lista del `MinigameDirector`.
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
  `TennisStartMenu` con la mano de la raqueta.
- **Tenis: mano de la raqueta.** En el menu de espera, la flecha derecha del Joy-Con izquierdo (A en el
  ZapBox izquierdo) cambia entre mano derecha, mano izquierda y las dos. Se guarda entre partidas. Con
  la izquierda se crea sola una *Left Racket Contact Point* espejo de la derecha (o asigna la tuya en
  `TennisMinigame > Left Racket Point`).

### Varios jugadores y camaras

Sin nada mas, un minijuego es **1 jugador con 2 mandos** (como el tenis). Para cambiarlo, añade
**`MinigamePlayers`** a la raiz (junto a `MinigameStartMenu`) y, para las camaras, **`MinigameCameraRig`**.

| Ajuste de `MinigamePlayers` | Que hace |
|---|---|
| *Controllers* | **Pair**: cada jugador usa 2 mandos (uno por mano). **Single**: 1 mando por jugador. |
| *Min / Max Players* | Cuantos pueden jugar (hasta 8). *Max* = 1 es un juego de un jugador. |
| *Teams* | Equipos (1 = cada uno por su cuenta). Los jugadores se reparten al unirse. |
| *Player One Rig* | El rig que ya esta en la escena para el jugador 1 (p. ej. `First Person Player`). |
| *Player Rig Prefab* | Se crea uno por cada jugador mas (o para todos si *Player One Rig* esta vacio). |
| *Spawn Points* | Donde aparece cada jugador (si faltan, se colocan en fila). |
| *One / Two / Three / Four Or More Players* | La camara segun cuantos jueguen (ver abajo). |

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
- La pantalla dividida usa las capas `Camera P1`...`Camera P4`; se crean solas al abrir el proyecto
  (o con **Tools > Minigames > Add Split-Screen Camera Layers**).
- `cameras.ViewportOf(jugador)` y `cameras.CameraOf(jugador)` dicen donde se ve cada jugador (para
  colocar su HUD o calcular direcciones).

**Unirse (sala de espera):** con *Max Players* > 1 (o *Single* con un jugador) el menu muestra una
sala de espera en lugar de la ventana de sincronizacion:

- Pulsar un boton en un mando libre une a un jugador. Con *Pair*, el segundo mando completa al
  jugador al que le falta esa mano (Joy-Con: su propia mano; ZapBox: A en el mando de la mano derecha).
- Arriba (X / flecha arriba / gatillo) cambia de equipo. Mantener + o − un momento hace salir.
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
   las gradas del tenis: textura con clave `Banner` (todas) o `Banner/1`, `Banner/2`... (una por grada).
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

**Imagenes:** los sprites para UI deben importarse como *Sprite (2D and UI)*; las texturas de
pancartas como *Default* (proporcion de la pancarta ≈ 10:1 para que no se deformen).

---

## 8. Registrar el minijuego

1. **Assets > Create > Minigames > Definition**: nombre, duracion, puntos para ganar y el prefab.
2. Añadelo a la lista (*playlist*) del `MinigameDirector`.

---

## 9. Prueba final antes de enseñarlo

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

- Si las pancartas tematizadas salen rosas en la build, añade `Unlit/Texture` en
  *Project Settings > Graphics > Always Included Shaders* (o asigna un material en
  *Banner Material Template* de `TennisThemeTarget`).
- Si un texto se ve cortado en vertical, añade su RectTransform a `ResponsiveCanvas` o activa *Auto Size*.
- Si al cambiar un componente por su version generica (seccion 3, paso 5) el campo *Script* no
  acepta el nuevo, comprueba que el Inspector esta en modo **Debug** y que el script compila.
