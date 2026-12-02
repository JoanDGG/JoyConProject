# Tennis arcade

`TennisMinigame` is a small one-stick rally game built on `MinigameBehaviour`. It moves the player left and right, steers a simple opponent toward the ball, simulates the ball arc and bounces, awards points, and ends the match when either side reaches `Points To Win`. Player points are added to the shared minigame score.

## Probar la escena ya configurada

Abre `Assets/Scenes/Tennis.unity` y pulsa **Play**. La escena conserva los objetos de cancha, cámara y mandos configurados en el editor. `Tennis Match` tiene `TennisStartMenu`: al cargar, muestra el menú de espera y no inicia el rally. Conecta ambos JoyCon y mantenlos quietos hasta verlos como conectados y calibrados; después pulsa **A en el JoyCon derecho**. En el Inspector del componente puedes configurar duración, requisito de calibración, título y texto del botón.

El `JoyConCylinderMover` del JoyCon izquierdo envía su eje X de stick al transform del jugador, limitado al ancho de la cancha. El mismo componente continúa usando acelerómetro y gyro para animar el mando físico. En el JoyCon derecho, el acelerómetro mueve el mando arriba/abajo y el gyro lo rota; su pose controla el punto de contacto de la pelota. Para reutilizar el modo híbrido, asigna un `Stick Movement Target` al `JoyConCylinderMover` y configura su velocidad y límites horizontales. Deja `Movement Input Source` en `Accelerometer Translation` y habilita la rotación por gyro si también quieres que el objeto del mando siga el movimiento físico.

La escena de prueba ejecuta directamente el ciclo `Begin`/`Tick` del minijuego para que puedas probarlo sin crear un prefab primero. Para agregar tenis al playlist, sigue la configuración de prefab que se describe abajo.

## Build the prefab

1. Make a court on the X/Z plane. The near baseline uses negative Z; the far baseline uses positive Z; set `Net Z` to the court's middle.
2. Create a root GameObject and add `TennisMinigame`.
3. Add child objects for `Player`, `Opponent`, and `Ball`. The ball is moved by the script; it does not need a Rigidbody or Collider.
4. Add a child transform to each player for racket contact position. Place each near waist height and toward the net. Assign them as `Player Racket Point` and `Opponent Racket Point`.
5. Assign the five references on `TennisMinigame`. Set the player and opponent to their baseline Z positions and adjust `Near Baseline Z`, `Far Baseline Z`, and `Net Z` to match the court.
6. Save the root as a prefab, create a `MinigameDefinition`, assign the prefab, and add that definition to the `MinigameDirector` playlist.
7. Make sure the director receives a `JoyConInputSource`. The player uses the horizontal value of `Controller.Move`.

The ball simulation uses world X for court width and world Z for court length. The opponent is intentionally basic and moves along its baseline to meet the ball. Tune `Hit Radius`, `Opponent Speed`, `Serve Speed`, `Hit Speed`, and `Hit Lift` in the Inspector to change difficulty and rally length.

The score overlay is drawn with Unity IMGUI so the prototype needs no Canvas or text assets. Replace `OnGUI` with the project's HUD when one is available.
