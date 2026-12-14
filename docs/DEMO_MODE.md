# Modo demostración de Turnero

La demo permite que un visitante entre como **Recepción** (rol `Ingreso`) o como
**Médico** (rol `Medico`) sin escribir usuario ni contraseña.

Reutiliza el flujo de autenticación existente:

1. `IFirebaseAuthService.LoginAsync()` valida las credenciales.
2. Firebase devuelve `LocalId` e `IdToken`.
3. La aplicación busca el usuario con `UserManager.FindByIdAsync(LocalId)`.
4. ASP.NET Identity aporta el usuario y sus roles.
5. Turnero crea la cookie con `IdentityConstants.ApplicationScheme`.

No usa Firebase Custom Tokens, no crea usuarios, roles ni claims, y no acepta
credenciales, UID ni roles desde el cliente.

## 1. Variables de entorno

`DemoMode:Enabled` es `false` por defecto.

| Variable | Obligatoria | Descripción |
| --- | --- | --- |
| `DemoMode__Enabled` | Sí (para activar) | `true` habilita la demo. |
| `DemoMode__Access__Ingreso__Email` | Sí | Cuenta Firebase del perfil Recepción. |
| `DemoMode__Access__Ingreso__Password` | Sí | Contraseña de esa cuenta (mínimo 8 caracteres). |
| `DemoMode__Access__Medico__Email` | Sí | Cuenta Firebase del perfil Médico. |
| `DemoMode__Access__Medico__Password` | Sí | Contraseña de esa cuenta (mínimo 8 caracteres). |
| `DemoMode__AllowInProduction` | Sí en Production | Confirmación explícita para habilitar la demo en un entorno `Production`. |

Si `DemoMode__Enabled=true` y falta cualquier credencial, o los correos son
iguales, la aplicación **no inicia** y muestra el error de configuración. Los
mensajes de error no incluyen contraseñas.

Las contraseñas solo viven en la configuración privada del servidor (`.env`,
Docker secrets o variables de entorno del panel). No se guardan en
`appsettings.json`, en el repositorio, en logs, en cookies ni en respuestas.

Un ejemplo de `.env` **sin credenciales reales**:

```dotenv
DemoMode__Enabled=false
# DemoMode__Access__Ingreso__Email=
# DemoMode__Access__Ingreso__Password=
# DemoMode__Access__Medico__Email=
# DemoMode__Access__Medico__Password=
# DemoMode__AllowInProduction=
```

## 2. Crear las dos cuentas

Usá una instancia aislada: base PostgreSQL exclusiva y, preferentemente, un
proyecto Firebase exclusivo de demostración. Datos ficticios, nunca datos
clínicos reales.

### 2.1 En Firebase Authentication

1. Creá el proyecto de demostración en Firebase.
2. Habilitá el proveedor **Email/Password**.
3. Creá dos usuarios con correo y contraseña:
   - `demo.ingreso@turnero.demo`
   - `demo.medico@turnero.demo`
4. Anotá el **UID** de cada usuario.
5. Asigná el claim custom `role`:
   - usuario de Recepción: `role = Ingreso`
   - usuario Médico: `role = Medico`

El claim se puede asignar con el SDK Admin (script local, nunca en la app):

```csharp
await FirebaseAuth.DefaultInstance.SetCustomUserClaimsAsync(uid, new Dictionary<string, object>
{
    ["role"] = "Ingreso" // o "Medico"
});
```

### 2.2 En ASP.NET Identity

El `Id` del usuario de Identity debe ser **exactamente** el UID de Firebase.
La demo no crea usuarios: si el usuario no existe, el acceso se rechaza.

Con la aplicación detenida, en la base de demostración:

```sql
-- Roles
INSERT INTO "AspNetRoles" ("Id", "Name", "NormalizedName", "ConcurrencyStamp")
VALUES ('ingreso-role-id', 'Ingreso', 'INGRESO', gen_random_uuid()::text),
       ('medico-role-id', 'Medico', 'MEDICO', gen_random_uuid()::text)
ON CONFLICT DO NOTHING;

-- Usuarios (Id = UID de Firebase)
INSERT INTO "AspNetUsers" ("Id", "UserName", "NormalizedUserName", "Email",
                           "NormalizedEmail", "EmailConfirmed", "PasswordHash",
                           "SecurityStamp", "ConcurrencyStamp", "LockoutEnabled",
                           "AccessFailedCount")
VALUES ('<FIREBASE_UID_INGRESO>', 'Demo Recepción', 'DEMO RECEPCION',
        'demo.ingreso@turnero.demo', 'DEMO.INGRESO@TURNERO.DEMO', true,
        NULL, gen_random_uuid()::text, gen_random_uuid()::text, true, 0),
       ('<FIREBASE_UID_MEDICO>', 'Demo Médico', 'DEMO MEDICO',
        'demo.medico@turnero.demo', 'DEMO.MEDICO@TURNERO.DEMO', true,
        NULL, gen_random_uuid()::text, gen_random_uuid()::text, true, 0);

-- Cada usuario con exactamente un rol
INSERT INTO "AspNetUserRoles" ("UserId", "RoleId")
VALUES ('<FIREBASE_UID_INGRESO>', 'ingreso-role-id'),
       ('<FIREBASE_UID_MEDICO>', 'medico-role-id');
```

La contraseña no se guarda en Identity: la valida Firebase. El acceso demo exige
que el usuario tenga **exactamente** el rol esperado y que el claim `role` de
Firebase no lo contradiga.

### 2.3 Datos ficticios

Creá los datos de la demo con la aplicación normal de la instancia aislada
(por ejemplo, entrando con un usuario `Admin` de la demo). No se crean pacientes
ni turnos automáticamente al iniciar la aplicación.

Sugerencia: 1 médico asociado al usuario demo de Médico, 5 a 10 pacientes
ficticios con historia clínica de ejemplo y turnos para la fecha actual.

## 3. Restricciones de escritura

El filtro `DemoModeWriteFilter` corre en el backend para todos los controllers
cuando `DemoMode__Enabled=true`. Falla cerrado: solo permite una lista explícita.

Permitido:

- `POST /Turns/Create` y `PUT /Turns/Edit` (respetan los roles actuales).
- Lecturas: Dashboard, agenda, detalles, fichas, PDF, exportaciones.
- POST que solo consultan: `Turns/InitializeTurns`, `Turns/CheckTurn`,
  `Turns/ExportExcel`, `Turns/ExportPdf`, `Dashboard/GetDashboardData`,
  `Patients/InitializePatients`, `Allergies/InitializeAllergies`,
  `Visits/InitializeVisits`, `Vaccines/InitializeVaccines`,
  `PermMed/Initialize`, `GrowthChart/Initialize`.

Bloqueado: pacientes (crear/editar/eliminar), historias clínicas, consultas,
alergias, vacunas, antecedentes, medicación, crecimiento, disponibilidad,
horarios, configuración, usuarios, roles, eliminación de turnos, `Turns/Accessed`,
Mercado Pago y `/api/public/turns`.

`DemoModePageFilter` bloquea los POST de Razor Pages (gestión de cuenta y
cambio de contraseña); el cierre de sesión sigue permitido.

Con `DemoMode__Enabled=false` ambos filtros no hacen nada: producción conserva
su comportamiento actual.

## 4. Habilitar la demo en Dokploy

1. Creá una aplicación y una base PostgreSQL nuevas, exclusivas de la demo.
2. Cargá las variables de entorno de esa instancia:

   ```dotenv
   DemoMode__Enabled=true
   DemoMode__AllowInProduction=true
   DemoMode__Access__Ingreso__Email=...
   DemoMode__Access__Ingreso__Password=...
   DemoMode__Access__Medico__Email=...
   DemoMode__Access__Medico__Password=...
   ```

3. Cargá también las credenciales de Firebase **del proyecto de demostración**
   (`Firebase__CredentialsJson` o los campos `Firebase__*`) y la cadena de
   conexión de la base de demostración.
4. Hacé el deploy. Si la configuración está incompleta, el contenedor no inicia
   y el log muestra qué variable falta (sin mostrar contraseñas).
5. Verificá `GET /demo`. La pantalla debe mostrar las dos opciones.
6. Probá ambos botones. Cada uno debe entrar a `/Turns` con el rol correcto.
7. Publicá la URL de la demo. El login tradicional sigue disponible con las
   cuentas de la base de demostración.

Para apagar la demo: `DemoMode__Enabled=false` y redeploy. La pantalla `/demo`
informa que la demo no está disponible.

## 5. Riesgos y restricciones pendientes

- La demo comparte la cookie `Identity.Application` del login normal. Debe
  correr en un dominio y base separados de producción.
- `DemoMode__AllowInProduction` es una barrera operativa, no técnica: protege
  contra el encendido accidental, no contra una mala configuración deliberada.
- Los POST públicos (`/api/public/turns`) quedan bloqueados en demo, por lo que
  el alta de turnos desde la web pública no funciona en la instancia demo.
- Las operaciones permitidas (crear y editar turnos) modifican la base demo.
  Conviene reiniciar/restaurar los datos periódicamente.
- El rate limiting es por IP y en memoria: no se comparte entre réplicas.
- Las contraseñas configuradas no se validan contra Firebase al iniciar; una
  contraseña incorrecta solo se detecta al usar la demo (el acceso falla con 403).
