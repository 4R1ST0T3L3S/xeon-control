# Auditoría de Xeon Control (Codex, GPT-6)

## Resumen

27 hallazgos: 2 críticos, 13 altos, 9 medios y 3 bajos.  
El más grave dejó el ventilador simulado al 15 % con un núcleo válido a 79 °C. Otro fallo impidió devolver el control a la placa tras un único error transitorio.  
De 21 casos nuevos, 20 fallaron en la comprobación prevista. Uno quedó bloqueado antes de medir el comportamiento.  
La auditoría se hizo en la copia. Solo se añadieron pruebas y este informe al proyecto. El equipo instalado siguió fuera de las pruebas.

## Compilación y pruebas dentro del candado

- compilar: OK para núcleo, servicio, ventana y pruebas, en configuración optimizada con Roslyn y referencias de .NET Framework 4.8. El primer intento con `dotnet test` devolvió `No .NET SDKs were found.` La ruta de SDK de `actualizar.ps1` dio `CommandNotFoundException`. El tercer método compiló los fuentes y ejecutó xUnit Console 2.9.2. Solo se ejecutó el ensamblado de pruebas.
- pruebas existentes: 56 pasan, 6 fallan. Las seis fallan en `NamedPipeClientStream.Connect` con `System.TimeoutException: Se excedió el tiempo de espera de la operación.` Una tubería mínima con nombre aleatorio y permisos predeterminados dio el mismo error en este entorno. Estos seis resultados no demuestran seis defectos del servidor.
- pruebas nuevas:
  - `AuditoriaMotorPruebas.cs`:
    - UnNucleoInvalidoNoOcultaOtroA79Grados → FALLA como se esperaba.
    - ReintentaDevolverLaCpuTrasUnFalloTransitorio → FALLA como se esperaba.
    - ReintentaDevolverLaGraficaEnSola → FALLA como se esperaba.
    - UnNucleoCalienteQueDesapareceNoAutorizaBajarAlMinimo → FALLA como se esperaba.
    - PideCienAntesDeEsperarAlRegistro → FALLA como se esperaba.
    - UnaLecturaRetenidaNoImpideConsultarElEstado → FALLA como se esperaba.
    - UnaEscrituraRechazadaNoConfirmaControl → FALLA como se esperaba.
    - ElArranqueConCeroNoPublicaTemperaturaValida → FALLA como se esperaba.
    - PerderElSensorGpuNoReduceLaProteccion → FALLA como se esperaba.
    - CambiarDeTurboANocheRespetaLaBajadaPorSegundo → FALLA como se esperaba.
    - UnEstadoYaEntregadoConservaElModoDeSuMuestra → FALLA como se esperaba.
  - `AuditoriaTuberiaPruebas.cs`:
    - LaAclDeOrdenesNoConcedeEscrituraATodosLosAutenticados → FALLA como se esperaba.
    - UnAcuseSinLecturasNoEsUnMensajeDeEstado → FALLA como se esperaba.
    - ComunicaQueNoHaPodidoEmpezarAEscuchar → FALLA como se esperaba.
    - LaConsultaDelPanelProsigueMientrasLasLucesResponden → no ejecutada la comprobación USB. xUnit registra FALLO por tiempo de espera en la conexión inicial.
  - `AuditoriaAjustesPruebas.cs`:
    - AvisaSiElCambioNoQuedaGuardado (modo, gráfica y luces, 3 casos) → FALLA como se esperaba.
    - UnLectorAbiertoConservaLaVersionAnterior (motor y ventana, 2 casos) → FALLA como se esperaba.
  - `AuditoriaLucesPruebas.cs`:
    - ReintentaAunqueSeAtraseElReloj → FALLA como se esperaba.

## Hallazgos (del más grave al menos grave)

### H1 · CRÍTICO · Un sensor imposible oculta un núcleo a 79 °C

- Dónde: `servicio/EquipoReal.cs:103`, `nucleo/Motor.cs:87`, `nucleo/Regulador.cs:30`
- Qué pasa: El adaptador elige el máximo antes de validar el rango. Si ese máximo es inválido, el regulador descarta también la evidencia de que otro núcleo supera los 76 °C.
- Cuándo ocurre: Con el ventilador al 15 %, llegan 150 y 79 °C. La prueba obtiene otro 15 % en el mismo paso en que correspondía el 100 %.
- Prueba: UnNucleoInvalidoNoOcultaOtroA79Grados
- Seguridad: comprobado
- Arreglo propuesto: Validar cada núcleo antes de calcular el máximo y hacer que el motor dé prioridad a cualquier núcleo válido de al menos 76 °C.

### H2 · CRÍTICO · Una devolución fallida puede dejar los ventiladores en manual

- Dónde: `nucleo/Motor.cs:116`, `nucleo/Motor.cs:148`, `nucleo/Motor.cs:268`
- Qué pasa: El motor da la devolución por hecha antes de llamar al hardware. Si la llamada falla, olvida que el control sigue pendiente.
- Cuándo ocurre: Tras perder la temperatura de CPU, una primera devolución fallida dejó el equipo simulado al 15 % durante los pasos posteriores. En la GPU, cambiar a «sola» dejó el 60 % incluso tras la limpieza final.
- Prueba: ReintentaDevolverLaCpuTrasUnFalloTransitorio, ReintentaDevolverLaGraficaEnSola
- Seguridad: comprobado
- Arreglo propuesto: Conservar la devolución pendiente hasta que el adaptador confirme el éxito. Reintentar y publicar el fallo mientras tanto.

### H3 · ALTO · El servicio puede seguir figurando en marcha después de morir el bucle

- Dónde: `servicio/Programa.cs:197`, `servicio/Programa.cs:309`, `servicio/Programa.cs:313`, `servicio/Servicio.cs:55`
- Qué pasa: La limpieza activa la misma señal que identifica una parada solicitada. Cuando el hilo devuelve un error, la condición para terminar el proceso y activar la recuperación de Windows ya es falsa.
- Cuándo ocurre: Después de un arranque correcto, una excepción llega al manejador exterior del bucle. Se intenta devolver el control a la placa, termina el hilo y el servicio queda sin motor ni tubería.
- Prueba: solo lectura del código
- Seguridad: comprobado
- Arreglo propuesto: Distinguir la orden externa de parada del aviso interno de limpieza. Comunicar la salida inesperada a Windows y verificar su política de reinicio a los 5 s.

### H4 · ALTO · Perder solo el sensor más caliente permite bajar hasta el mínimo

- Dónde: `servicio/EquipoReal.cs:103`, `nucleo/Motor.cs:87`, `nucleo/Lectura.cs:7`
- Qué pasa: Los núcleos sin lectura desaparecen de la lista. Mientras quede uno válido, el motor sigue regulando y pierde la identidad del núcleo ausente.
- Cuándo ocurre: La prueba parte de 50 y 79 °C. Desaparece el segundo sensor y el primero sigue a 50 °C. Sin saber si el segundo se enfrió, el motor baja del 100 al 15 %.
- Prueba: UnNucleoCalienteQueDesapareceNoAutorizaBajarAlMinimo
- Seguridad: comprobado
- Arreglo propuesto: Conservar la identidad y antigüedad de cada sensor. Aplicar una política conservadora cuando se pierde el que motivó la protección.

### H5 · ALTO · Escribir el registro puede retrasar la orden del 100 %

- Dónde: `nucleo/Motor.cs:90`, `nucleo/Motor.cs:109`, `servicio/Registro.cs:20`
- Qué pasa: El motor escribe el aviso de seguridad antes de ordenar la subida. El registro toma un cerrojo y escribe en disco de forma síncrona.
- Cuándo ocurre: Con el equipo simulado al 15 %, llega una lectura de 76 °C. Mientras el registro está retenido, el motor ni siquiera llama al control para pedir el 100 %.
- Prueba: PideCienAntesDeEsperarAlRegistro
- Seguridad: comprobado
- Arreglo propuesto: Enviar primero la orden de seguridad y sacar la escritura del registro del hilo térmico.

### H6 · ALTO · Un controlador bloqueado detiene la regulación y tapa el diagnóstico

- Dónde: `nucleo/Motor.cs:69`, `nucleo/Motor.cs:78`, `nucleo/Motor.cs:208`, `servicio/EquipoReal.cs:129`, `servicio/Servicio.cs:89`
- Qué pasa: La lectura de hardware ocupa el mismo cerrojo que la consulta de estado. No hay un vigilante independiente de los pasos del motor. La parada espera cinco segundos al hilo y omite el resultado.
- Cuándo ocurre: Con una lectura retenida, el motor no alcanza el siguiente ajuste y la consulta de estado sigue esperando. Si el controlador nunca vuelve, tampoco se alcanza la limpieza ordinaria del bucle.
- Prueba: UnaLecturaRetenidaNoImpideConsultarElEstado
- Seguridad: comprobado
- Arreglo propuesto: Publicar la última muestra con su edad fuera del cerrojo de E/S. Vigilar el avance desde fuera del hilo bloqueable y coordinar una recuperación sin dos escritores.

### H7 · ALTO · El motor declara control aunque falle la escritura

- Dónde: `nucleo/Motor.cs:106`, `nucleo/Motor.cs:165`, `servicio/EquipoReal.cs:84`
- Qué pasa: El motor pone control=1 antes de escribir y lo mantiene tras una excepción. El adaptador real también retorna normalmente si falta el control del ventilador.
- Cuándo ocurre: A 78 °C, el equipo simulado rechaza la escritura. El estado informa de control activo aunque el equipo no recibió ningún porcentaje. El motor vuelve a intentar la escritura en pasos posteriores.
- Prueba: UnaEscrituraRechazadaNoConfirmaControl
- Seguridad: comprobado
- Arreglo propuesto: Hacer que el adaptador comunique el resultado. Distinguir porcentaje pedido, escritura aceptada y giro observado.

### H8 · ALTO · El servicio admite 0 °C como lectura inicial

- Dónde: `nucleo/Regulador.cs:30`, `nucleo/Motor.cs:167`, `servicio/Programa.cs:237`
- Qué pasa: El regulador rechaza el cero, pero el estado publica 0 °C y el arranque solo comprueba que haya un valor. El panel puede clasificar ese cero como nominal.
- Cuándo ocurre: Si los sensores empiezan devolviendo cero, el servicio puede anunciar un inicio correcto sin haber aplicado una orden de CPU. Una lectura inicial nula sí sigue la ruta de error.
- Prueba: ElArranqueConCeroNoPublicaTemperaturaValida
- Seguridad: comprobado
- Arreglo propuesto: Usar el mismo criterio de validez para regular, publicar y aceptar el arranque. Señalar explícitamente el arranque sin control.

### H9 · ALTO · Perder la temperatura de GPU anula su protección

- Dónde: `nucleo/Motor.cs:131`, `servicio/EquipoReal.cs:139`
- Qué pasa: En modo fijo, una lectura ausente devuelve la gráfica al porcentaje elegido. Se puede perder el refuerzo por temperatura en un solo paso.
- Cuándo ocurre: Con la GPU al 60 %, una muestra de 85 °C pide el 100 %. Si la siguiente muestra es nula, la prueba obtiene 60 % sin haber observado enfriamiento.
- Prueba: PerderElSensorGpuNoReduceLaProteccion
- Seguridad: comprobado
- Arreglo propuesto: Mantener una salida conservadora o devolver el control al firmware hasta obtener una lectura válida.

### H10 · ALTO · Cambiar de modo se salta la rampa

- Dónde: `nucleo/Regulador.cs:71`, `nucleo.pruebas/ReguladorPruebas.cs:73`
- Qué pasa: El primer paso de un modo nuevo aplica directamente su objetivo. Así se pueden perder decenas de puntos de ventilación en un segundo.
- Cuándo ocurre: A 60 °C, pasar de Turbo a Noche produce 100 → 10 % en un paso. La regla de bajada permite llegar a 99 %. La prueba existente SecuenciaE exige expresamente un salto inmediato.
- Prueba: CambiarDeTurboANocheRespetaLaBajadaPorSegundo
- Seguridad: comprobado
- Arreglo propuesto: Mantener la salida anterior al cambiar de modo y aplicar la rampa acordada. Conservar la prioridad inmediata del 100 % térmico y actualizar la expectativa antigua.

### H11 · ALTO · Dos motores de Xeon Control pueden escribir en el mismo equipo

- Dónde: `servicio/Programa.cs:176`, `servicio/Programa.cs:235`, `servicio/Programa.cs:245`, `servicio/Programa.cs:339`
- Qué pasa: La exclusión inicial busca FanControl.Service. La consola de control y el servicio de Xeon Control carecen de exclusión mutua sobre el hardware. La primera escritura precede incluso a abrir la tubería.
- Cuándo ocurre: Si ya existe un motor y se inicia otra instancia con acceso al equipo, ambas pueden emitir órdenes. La limpieza de una también puede devolver el control mientras la otra sigue activa.
- Prueba: solo lectura del código
- Seguridad: comprobado
- Arreglo propuesto: Adquirir una exclusión de escritor para todo el equipo antes de abrirlo. Mantenerla hasta terminar la devolución y el cierre.

### H12 · ALTO · Cancelar la consola durante el arranque permite una escritura posterior a la limpieza

- Dónde: `servicio/Programa.cs:145`, `servicio/Programa.cs:193`, `servicio/Programa.cs:220`, `servicio/Programa.cs:235`
- Qué pasa: La cancelación puede marcar la limpieza como terminada antes de que exista el motor. El arranque continúa y ejecuta el primer paso sin comprobar la señal de parada.
- Cuándo ocurre: Si la cancelación llega durante la apertura o el calentamiento de sensores, la limpieza inicial encuentra el motor vacío. Después se aplica el porcentaje y la limpieza final sale por la marca anterior.
- Prueba: solo lectura del código
- Seguridad: comprobado
- Arreglo propuesto: Hacer que el manejador solo solicite la parada. Dejar la propiedad y la limpieza de recursos en el hilo que los crea, con una comprobación antes de la primera escritura.

### H13 · ALTO · Una actualización parcial puede dejar el servicio sin una versión arrancable

- Dónde: `actualizar.ps1:23`, `actualizar.ps1:25`, `actualizar.ps1:27`, `actualizar.ps1:34`
- Qué pasa: El guion copia sobre la instalación después de pararla y trata de arrancar lo que haya quedado. No conserva una versión anterior para recuperarla. La comprobación final tampoco exige que pedir estado termine bien.
- Cuándo ocurre: Si falla una copia intermedia, puede quedar una mezcla de binarios. Si la copia termina pero el motor no responde, el guion puede imprimir una línea de estado vacía sin declarar el fallo.
- Prueba: solo lectura del código
- Seguridad: comprobado
- Arreglo propuesto: Preparar y verificar la versión completa antes de parar. Conservar la anterior y restaurarla si fallan la copia, el arranque o una consulta válida de salud.

### H14 · ALTO · Tras una terminación forzada se desconoce quién controla el ventilador

- Dónde: `servicio/Programa.cs:209`, `servicio/Programa.cs:313`, `servicio/EquipoReal.cs:88`
- Qué pasa: La devolución explícita depende de que el proceso pueda ejecutar la limpieza. La copia no demuestra que la placa recupere automáticamente el control al desaparecer el proceso.
- Cuándo ocurre: Si el proceso desaparece mientras está aplicado un porcentaje bajo, queda un intervalo hasta que otro controlador toma el mando. El porcentaje físico durante ese intervalo no está verificado.
- Prueba: solo lectura del código
- Seguridad: sospecha
- Arreglo propuesto: Verificar en banco la devolución autónoma de esa placa. Si conserva el último porcentaje, establecer una protección independiente del proceso.

### H15 · ALTO · La sonda de medida sigue la prueba de carga sin temperatura máxima

- Dónde: `sonda/Curva.cs:128`, `sonda/Curva.cs:142`, `sonda/Curva.cs:153`, `sonda/Curva.cs:213`
- Qué pasa: En la herramienta de medida, una temperatura ausente se convierte en NaN. La comparación de aviso resulta falsa y el bucle puede avanzar al siguiente escalón de ventilación.
- Cuándo ocurre: Durante una fase de carga, el sensor máximo deja de dar valores pero los demás siguen actualizándose. El criterio de estabilidad o el fin del intervalo permiten continuar la fase.
- Prueba: solo lectura del código
- Seguridad: comprobado
- Arreglo propuesto: Cancelar la fase al perder la lectura de seguridad, retirar la carga y pasar por una única ruta de devolución del control.

### H16 · MEDIO · El permiso de órdenes se extiende a los usuarios autenticados locales

- Dónde: `nucleo/ServidorTuberia.cs:48`, `nucleo/ServidorTuberia.cs:63`, `nucleo/Motor.cs:185`, `nucleo/Motor.cs:216`
- Qué pasa: La lista de permisos concede escritura al grupo Usuarios autenticados y deniega el acceso de red. El motor autoriza por el contenido de la orden. Otro proceso con el mismo acceso que el panel puede pedir cambios de modo, gráfica o luces.
- Cuándo ocurre: Una aplicación local que tiene acceso al canal puede presentar las mismas órdenes que la bandeja. La prueba inspecciona el permiso concedido al grupo, sin cambiar de cuenta.
- Prueba: LaAclDeOrdenesNoConcedeEscrituraATodosLosAutenticados
- Seguridad: comprobado
- Arreglo propuesto: Limitar las órdenes a las cuentas o sesiones que autorice el dueño. Una lista por usuario sigue autorizando los procesos de ese usuario.

### H17 · MEDIO · El panel acepta un estado sin validar el origen ni el contenido mínimo

- Dónde: `nucleo/ClienteTuberia.cs:18`, `nucleo/ClienteTuberia.cs:28`, `nucleo/Estado.cs:49`, `ventana/Ventana.cs:381`
- Qué pasa: El cliente confía en el nombre de la tubería. El panel acepta cualquier línea no vacía que no empiece por «error». Un simple «ok» se convierte en un estado Automático sin lecturas.
- Cuándo ocurre: La prueba entrega un acuse ordinario al lector de estados y este fabrica un estado. Si otro proceso ocupase el nombre antes que el servicio, el cliente carece de una comprobación de identidad para detectarlo.
- Prueba: UnAcuseSinLecturasNoEsUnMensajeDeEstado (contenido). Solo lectura del código para el origen
- Seguridad: comprobado
- Arreglo propuesto: Comprobar el propietario o identidad del servidor y reservar la primera instancia. Exigir campos mínimos de estado y limitar en bytes la respuesta antes de interpretarla.

### H18 · MEDIO · El servicio puede anunciar que está listo sin haber abierto la tubería

- Dónde: `nucleo/ServidorTuberia.cs:41`, `nucleo/ServidorTuberia.cs:94`, `nucleo/ServidorTuberia.cs:112`, `servicio/Programa.cs:266`
- Qué pasa: El constructor ignora el resultado de la espera de dos segundos. El hilo vuelve a intentar la apertura, pero el anfitrión ya puede comunicar que el arranque terminó bien.
- Cuándo ocurre: Con un nombre único que Windows no puede publicar, el constructor devuelve un servidor aparentemente válido. El comportamiento también importa si la apertura falla por permisos.
- Prueba: ComunicaQueNoHaPodidoEmpezarAEscuchar
- Seguridad: comprobado
- Arreglo propuesto: Comunicar al constructor la primera apertura o su error. Distinguir en la salud del servicio entre regulación disponible y panel incomunicado.

### H19 · MEDIO · Una orden de luces lenta deja al panel sin estado

- Dónde: `nucleo/ServidorTuberia.cs:110`, `nucleo/Motor.cs:198`, `servicio/LucesCorsair.cs:28`, `ventana/Ventana.cs:21`
- Qué pasa: El único hilo que atiende peticiones espera a que termine la orden USB. Hay nueve intercambios en la ruta correcta y el plazo de un segundo es por operación. El panel espera 600 ms.
- Cuándo ocurre: Mientras el controlador de luces tarda en contestar, una consulta normal puede vencer y el panel mostrar «Sin motor» aunque los ventiladores sigan regulándose en su hilo.
- Prueba: LaConsultaDelPanelProsigueMientrasLasLucesResponden (bloqueada en la conexión inicial). Solo lectura del código para la espera USB
- Seguridad: comprobado
- Arreglo propuesto: Sacar la operación USB del hilo que sirve el estado. Mantener un único escritor de luces y comunicar cuándo termina la orden.

### H20 · MEDIO · Las órdenes responden «ok» aunque el cambio no se guarde

- Dónde: `nucleo/Motor.cs:228`, `nucleo/Motor.cs:244`, `nucleo/Motor.cs:283`, `nucleo/GestorLuces.cs:51`, `nucleo/GestorLuces.cs:113`
- Qué pasa: Los dos métodos de guardado capturan el error y sus llamadores devuelven éxito. Tras reiniciar pueden reaparecer las preferencias anteriores.
- Cuándo ocurre: Con un directorio como destino de archivo, los cambios de modo, gráfica y luces responden «ok». Ninguno pudo escribirse.
- Prueba: AvisaSiElCambioNoQuedaGuardado (3 casos)
- Seguridad: comprobado
- Arreglo propuesto: Devolver un resultado que distinga «aplicado» y «guardado». Mostrar el fallo de persistencia al usuario.

### H21 · MEDIO · Los dos archivos de ajustes se sobrescriben en el mismo sitio

- Dónde: `nucleo/Ajustes.cs:81`, `nucleo/AjustesVentana.cs:81`
- Qué pasa: El guardado trunca y reescribe el destino. Una interrupción entre ambas operaciones puede dejar un archivo vacío o parcial. La carga sustituye los campos ausentes por sus valores predeterminados.
- Cuándo ocurre: Un lector abierto antes de guardar ve el contenido nuevo a través del mismo archivo. La prueba muestra la sobrescritura en ambos destinos. El corte de corriente es una consecuencia posible.
- Prueba: UnLectorAbiertoConservaLaVersionAnterior (2 casos)
- Seguridad: comprobado
- Arreglo propuesto: Escribir y vaciar un temporal en la misma carpeta. Sustituir el destino de forma atómica, contemplando también el primer guardado.

### H22 · MEDIO · La bandeja muestra cambios que el servicio aún no ha aceptado

- Dónde: `ventana/Ventana.cs:773`, `ventana/Ventana.cs:791`, `ventana/Ventana.cs:803`, `ventana/Ventana.cs:829`
- Qué pasa: La interfaz cambia el estado antes de enviar la orden e ignora la respuesta. Cada clic lanza una tarea independiente, sin garantizar el orden de llegada.
- Cuándo ocurre: Con el servicio ausente, el menú puede marcar el modo elegido. Con dos elecciones rápidas, la primera tarea puede llegar después de la segunda y dejar aplicado el modo anterior.
- Prueba: solo lectura del código
- Seguridad: comprobado
- Arreglo propuesto: Ordenar los envíos y distinguir la selección pendiente de la confirmada. Resolver los errores y refrescar el estado tras cada orden.

### H23 · MEDIO · La gráfica del panel oculta la intervención de seguridad

- Dónde: `ventana/Panel.cs:621`, `ventana/Panel.cs:638`, `nucleo/Regulador.cs:67`
- Qué pasa: La línea y el punto dibujados usan la curva del modo. El punto ignora el porcentaje pedido y la vista no señala que la protección térmica ha tomado el mando.
- Cuándo ocurre: En Noche, con una lectura válida de 76 °C, el regulador pide 100 % y el panel coloca el punto en 70 %. El indicador de ventilación usa otra lectura, tomada antes de la escritura.
- Prueba: solo lectura del código
- Seguridad: comprobado
- Arreglo propuesto: Mantener identificada la curva del modo, dibujar el punto de la orden real e indicar cuándo actúa la protección.

### H24 · MEDIO · A escalas altas pueden quedar controles fuera de la pantalla

- Dónde: `ventana/Estilo.cs:18`, `ventana/Ventana.cs:346`, `ventana/Ventana.cs:353`
- Qué pasa: El panel mide 774 píxeles de diseño multiplicados por la escala. Se ancla por abajo sin comprobar que su alto quepa en el área útil. El botón de ajustes está cerca del borde superior.
- Cuándo ocurre: Al 150 % ocupa 1.161 píxeles. En un monitor de 1.080 píxeles de alto, incluso antes de descontar la barra de tareas, la cabecera queda fuera y el panel fijo impide recuperarla arrastrando.
- Prueba: solo lectura del código
- Seguridad: comprobado
- Arreglo propuesto: Calcular el espacio útil del monitor del reloj y adaptar el contenido o permitir desplazamiento interno manteniendo el anclaje.

### H25 · BAJO · Una muestra ya entregada puede cambiar de modo retroactivamente

- Dónde: `nucleo/Motor.cs:53`, `nucleo/Motor.cs:227`, `servicio/Programa.cs:236`, `servicio/Programa.cs:270`
- Qué pasa: EstadoActual devuelve la misma instancia que modifica la siguiente orden. Un lector que conserva una muestra puede ver un modo nuevo junto al porcentaje del paso antiguo.
- Cuándo ocurre: La prueba conserva la muestra Automático al 15 % y pide Turbo. La misma muestra pasa a decir Turbo. La consola conserva una muestra entre su lectura inicial y su impresión.
- Prueba: UnEstadoYaEntregadoConservaElModoDeSuMuestra
- Seguridad: comprobado
- Arreglo propuesto: Entregar instantáneas independientes, incluidos los datos por núcleo, o publicar objetos inmutables.

### H26 · BAJO · Un atraso del reloj aplaza los reintentos de luces

- Dónde: `nucleo/GestorLuces.cs:65`, `servicio/Programa.cs:252`
- Qué pasa: El intervalo de reintento se mide con la hora UTC del sistema. Una diferencia negativa sigue contando como inferior a treinta segundos.
- Cuándo ocurre: Tras un fallo de USB, el reloj retrocede una hora. Aunque el dispositivo vuelve y transcurren 35 segundos desde el cambio, el gestor sigue sin aplicarle la preferencia.
- Prueba: ReintentaAunqueSeAtraseElReloj
- Seguridad: comprobado
- Arreglo propuesto: Medir intervalos con un reloj monotónico o reiniciar la referencia al detectar un salto hacia atrás.

### H27 · BAJO · Escape sigue ocultando el panel

- Dónde: `ventana/Ventana.cs:93`, `ventana/Ventana.cs:685`
- Qué pasa: El formulario tiene un manejador explícito para Escape. Es un atajo local dentro del panel y contradice la regla «sin atajos de teclado».
- Cuándo ocurre: Con el panel visible y enfocado, pulsar Escape llama a OcultarPanel.
- Prueba: solo lectura del código
- Seguridad: comprobado
- Arreglo propuesto: Retirar la acción asociada a Escape.

## Huecos de las pruebas

- Recuperación del servicio tras un fallo posterior al arranque, dependencia PawnIO ausente y parada con el controlador retenido.
- Suspensión y reanudación con muestras antiguas, pérdida parcial de sensores y contraste entre orden, control leído y RPM.
- Fallos en cada etapa de la actualización, conservación de la instalación anterior y recuperación de ajustes tras escritura interrumpida.
- Identidad de ambos extremos de la tubería, límite de bytes de la respuesta del cliente y plazo total de conexión, escritura y lectura. El cliente usa escritura síncrona y `ReadLineAsync` sin límite de longitud.
- Pantallas pequeñas, DPI distintos, cambio de monitor y consumo sostenido de recursos gráficos. En las rutas normales revisadas, los iconos nativos tienen su correspondiente `DestroyIcon`.

## Lo que no pude comprobar

- El último porcentaje físico tras una muerte brusca, el comportamiento del firmware y la configuración instalada de recuperación a los 5 s. Una temperatura constante tampoco demuestra por sí sola si el sensor entrega datos viejos.
- La conexión entre procesos dentro del candado, los permisos efectivos con otra cuenta y la posible suplantación del servidor. La prueba de permisos inspeccionó la lista de acceso en memoria.
- USB, RPM, corte de corriente, suspensión real y pantallas físicas. Las pruebas térmicas nuevas usan equipos simulados. Las curvas nominales y el uso de cultura invariable para los números sí se pudieron revisar.
