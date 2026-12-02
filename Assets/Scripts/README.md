# Arquitectura de JoyCon y minijuegos

## Componentes desacoplados

- `JoyConInputSource`: detecta un JoyCon, aplica deadzone al stick, calibra el gyro y publica `VirtualControllerState`. No mueve objetos.
- `JoyConMovementController`: consume el stick principal y mueve su propio objeto.
- `JoyConRotationController`: consume el stick secundario o gyro y rota su propio objeto.
- `JoyConStickVisual`: consume cualquiera de los sticks y anima una malla de joystick.
- `MinigameDirector`: controla playlist, reloj, puntuación y ciclo de vida.
- `MinigameDefinition` y `MinigameBehaviour`: datos y ciclo común de cada minijuego.

Los tres controladores de gameplay solo dependen de `JoyConInputSource` y su estado público. No acceden a `InputSystem` ni al paquete Switch.

## Montaje recomendado

1. Crea un objeto persistente `JoyConInput` y añade `JoyConInputSource`. Elige si corresponde el JoyCon izquierdo o derecho.
2. Asigna ese mismo `JoyConInputSource` a `MinigameDirector` y a cada consumidor que necesite entrada.
3. Añade `JoyConMovementController` al objeto movible; `JoyConRotationController` al objeto rotatorio; `JoyConStickVisual` al objeto con la malla del stick.
4. En cada minijuego habilita los consumidores que necesite y configura sus velocidades, ejes y referencias.
5. Continúa usando `IMinigameContext.Controller` para que las reglas del minijuego lean el mismo snapshot sin depender de un objeto concreto.

## Compatibilidad

`JoyConCylinderMover` se conserva para que las escenas actuales sigan funcionando. Es el controlador legado, con modos avanzados de inclinación, traslación por acelerómetro, fusión de sensores y eventos de botones. El montaje nuevo no depende de él. Si migras una escena, evita dejar ambos sistemas escribiendo sobre el mismo objeto.

El proveedor nuevo ofrece sticks, aceleración y gyro con calibración básica. Los modos avanzados del legado todavía no se migraron al proveedor nuevo y sus opciones serializadas siguen en `JoyConCylinderMover`.

## Agregar minijuegos

1. Crea un asset con **Assets > Create > Minigames > Definition** y configura duración y prefab.
2. Añade al prefab una clase derivada de `MinigameBehaviour`.
3. Lee controles desde `IMinigameContext.Controller`, suma con `AddScore` y termina con `Complete` o `Finish`.
4. Agrega la definición al playlist del `MinigameDirector`.

`MinigameStarter` muestra movimiento y puntuación como ejemplo.
