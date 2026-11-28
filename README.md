# Sistema Distribuido de Autenticación y Seguridad

## Descripción

Proyecto desarrollado para la asignatura de **Aplicaciones Distribuidas** (Unidad 1 – Actividad Autónoma 1, Código `AA01`).

El proyecto implementa **3 APIs independientes** desarrolladas en ASP.NET Core Web API (.NET 10) y SQL Server, cada una con su propia base de datos, para gestionar el módulo distribuido de autenticación, seguridad, perfiles de usuario y notificaciones por correo electrónico real del sistema comercial (`Catalogo.Api`, `Inventario.Api` y `Pedidos.Api`).

Los servicios se comunican de forma sincrónica mediante **HTTP/JSON con `IHttpClientFactory`** (`BaseAddress` y `Timeout` explícitos), aplicando hash seguro con **BCrypt**, autenticación con **JWT**, inicio de sesión externo con **Google / OpenID Connect**, recuperación de contraseña con token temporal de un solo uso por correo real (SMTP) y control de acceso basado en roles (`Cliente` y `Administrador`).

---

## Paralelo y tema

**Paralelo:** Cuarto A Matutina

**Tema:** Módulo distribuido de autenticación, seguridad, gestión de perfiles y notificaciones

```text
Auth.Api            →  UsuariosAuth, TokensRecuperacion (AuthAutonomo1DB)
Usuarios.Api        →  Perfiles (UsuariosAutonomo1DB)
Notificaciones.Api  →  EnviosCorreo (NotificacionesAutonomo1DB)
```

---

## Entidades y arquitectura distribuida

### Microservicio 1: Auth.Api (`AuthAutonomo1DB`)

**UsuarioAuth (`UsuariosAuth`)**

Campos: `Id`, `Correo`, `PasswordHash`, `Rol` (`Cliente` / `Administrador`), `EstadoCuenta` (`Pendiente` / `Activa` / `Deshabilitada`), `IntentosFallidos`, `BloqueadoHasta`, `GoogleSub`, `FechaCreacion`

**TokenRecuperacion (`TokensRecuperacion`)**

Campos: `Id`, `UsuarioId`, `TokenHash`, `ExpiraEn`, `Usado`, `FechaCreacion`

Relación física interna:

```text
UsuariosAuth (1) ──────< (N) TokensRecuperacion
```

---

### Microservicio 2: Usuarios.Api (`UsuariosAutonomo1DB`)

**Perfil (`Perfiles`)**

Campos: `Id`, `UsuarioId`, `NombreCompleto`, `Correo`, `Telefono`, `Direccion`, `Ciudad`, `FechaCreacion`, `FechaActualizacion`

---

### Microservicio 3: Notificaciones.Api (`NotificacionesAutonomo1DB`)

**EnvioCorreo (`EnviosCorreo`)**

Campos: `Id`, `UsuarioId`, `Destinatario`, `Asunto`, `Tipo`, `Estado`, `DetalleError`, `FechaEnvio`

*(No se almacenan tokens de recuperación ni contraseñas en `NotificacionesAutonomo1DB`).*

---

### Diagrama de arquitectura y referencias lógicas

No existen llaves foráneas físicas entre bases de datos distintas ni `DbContext` compartidos; los microservicios se comunican vía HTTP/JSON con `IHttpClientFactory` y se relacionan lógicamente mediante `UsuarioId`:

```text
[Navegador / Postman]
        │
        ├──────────────────► Auth.Api (https://localhost:7252) ────────► AuthAutonomo1DB
        │                       │                    │
        │                       │ IHttpClientFactory │ IHttpClientFactory
        │                       │ (X-Service-Key)    │ (X-Service-Key)
        │                       ▼                    ▼
        ├──────────────► Usuarios.Api (7055)   Notificaciones.Api (7140)
        │                       │                    │
        │                       ▼                    ▼
        │               UsuariosAutonomo1DB    NotificacionesAutonomo1DB
        │                                            │
        │                                            ▼
        │                                     [SMTP Gmail Real]
```

---

## Flujos distribuidos obligatorios

1. **Registro (`Auth.Api` → `Usuarios.Api` → `Notificaciones.Api`)**
   - `POST /api/auth/register` (`RegisterDto`: `nombreCompleto`, `correo`, `password`, `confirmarPassword`).
   - `Auth.Api` valida correo único, hashea con `BCrypt`, crea la cuenta con rol `Cliente` en estado `Pendiente`, llama a `POST /api/perfiles/interno` en `Usuarios.Api` y, si tiene éxito, pasa a `Activa` y solicita correo de bienvenida a `POST /api/notificaciones/enviar` en `Notificaciones.Api`.
   - **Errores:** `400` si contraseñas no coinciden, `409` si correo duplicado, `503` si `Usuarios.Api` está caída o excede el timeout (la cuenta queda en `Pendiente`, sin activarse de forma inconsistente).

2. **Inicio de sesión local (`Auth.Api` → `Usuarios.Api`)**
   - `POST /api/auth/login` (`LoginDto`: `correo`, `password`).
   - Verifica estado `Activa`, bloqueo por 5 intentos fallidos (`423 Locked`) y hash `BCrypt`. Emite JWT propio (`200 OK` con `token` y datos del usuario; `401` si credenciales inválidas).
   - `Usuarios.Api` valida el JWT en `GET /api/perfiles/mi-perfil` (`401` sin token o vencido).

3. **Acceso con Google / OpenID Connect (`Auth.Api` → `Usuarios.Api`)**
   - Desde `wwwroot/index.html`, Google Identity Services entrega el `idToken` al iniciar sesión en el navegador.
   - `POST /api/auth/google` (`GoogleLoginDto`: `idToken`) valida firma, *issuer*, *audience*, expiración y `email_verified` con `GoogleJsonWebSignature.ValidateAsync`.
   - Vincula por `GoogleSub` (`sub`), asigna rol `Cliente`, crea perfil en `Usuarios.Api` si es nuevo y emite JWT propio.
   - **Errores:** `401` si token inválido, `409` si el correo ya pertenece a una cuenta local sin vinculación previa.

4. **Recuperación de contraseña (`Auth.Api` → `Notificaciones.Api`)**
   - `POST /api/auth/forgot-password` (`SolicitarRecuperacionDto`: `correo`) responde siempre `200 OK` genérico sin revelar si el correo existe. Genera token temporal de un solo uso (15 min), guarda su hash SHA-256 en `TokensRecuperacion` y llama a `Notificaciones.Api` para enviar el enlace real (`index.html?token=...`). Si `Notificaciones.Api` falla, no divulga el token.
   - `POST /api/auth/reset-password` (`RestablecerPasswordDto`: `token`, `nuevaPassword`, `confirmarPassword`) actualiza el hash `BCrypt` y marca el token como usado (`400` si está vencido, alterado o reutilizado).

5. **Gestión del perfil y cambio de contraseña (`Usuarios.Api` y `Auth.Api`)**
   - `GET /api/perfiles/mi-perfil` y `PUT /api/perfiles/mi-perfil` (`ActualizarPerfilDto`) permiten consultar y editar solo el perfil propio con JWT válido.
   - `GET /api/perfiles/{usuarioId}` devuelve `403 Forbidden` si un `Cliente` consulta un perfil ajeno.
   - `POST /api/auth/change-password` (`CambiarPasswordDto`) exige contraseña actual correcta (`400` si es errónea).

6. **Administración (`Auth.Api`)**
   - `GET /api/admin/usuarios`, `PUT /api/admin/usuarios/{id}/rol` (`CambiarRolDto`) y `PUT /api/admin/usuarios/{id}/estado` (`CambiarEstadoDto`), protegidos con `[Authorize(Roles = "Administrador")]` (`403` para clientes).
   - Seeding seguro del administrador inicial desde User Secrets y bloqueo (`400`) si se intenta deshabilitar o degradar al último administrador activo.

---

## Tecnologías utilizadas

- C#
- .NET 10
- ASP.NET Core Web API
- Entity Framework Core
- SQL Server
- JWT Bearer (`Microsoft.AspNetCore.Authentication.JwtBearer`)
- BCrypt (`BCrypt.Net-Next`)
- Google Auth (`Google.Apis.Auth`)
- OpenAPI / Swagger
- Postman
- Visual Studio

---

## Estructura del repositorio

```text
TrabajoAutonomo1/
│
├── Auth/
│   ├── Auth.slnx
│   └── Auth.Api/
│       └── Proyecto .NET + wwwroot/index.html
│
├── Usuarios/
│   ├── Usuarios.slnx
│   └── Usuarios.Api/
│       └── Proyecto .NET
│
├── Notificaciones/
│   ├── Notificaciones.slnx
│   └── Notificaciones.Api/
│       └── Proyecto .NET
│
├── SQL/
│   ├── AuthAutonomo1DB.sql
│   ├── UsuariosAutonomo1DB.sql
│   └── NotificacionesAutonomo1DB.sql
│
├── Postman/
│   └── Autonomo1AD.postman_collection.json
│
├── README.md
│
└── .gitignore
```

---

## Instrucciones de uso

### 1. Crear las bases de datos

Abrir SQL Server Management Studio (SSMS) y conectarse a la instancia local de SQL Server.

Ejecutar los archivos ubicados en la carpeta `SQL/`:

```text
SQL/AuthAutonomo1DB.sql
```

```text
SQL/UsuariosAutonomo1DB.sql
```

```text
SQL/NotificacionesAutonomo1DB.sql
```

---

### 2. Configurar conexiones y User Secrets (sin publicar secretos)

Revisar las cadenas de conexión en los archivos `appsettings.json` de cada proyecto (`Server=localhost;...`).

Configurar **Manage User Secrets** en cada proyecto desde Visual Studio (clic derecho en el proyecto → *Manage User Secrets*):

- **`Auth.Api`:**
```json
{
  "Jwt:Key": "CLAVE_SECRETA_COMPARTIDA_MINIMO_32_CARACTERES",
  "ServiceAuth:ApiKey": "CLAVE_INTERNA_ENTRE_SERVICIOS",
  "Google:ClientId": "TU_CLIENT_ID_DE_GOOGLE.apps.googleusercontent.com",
  "AdminSeed:Email": "admin@empresa.com",
  "AdminSeed:Password": "TU_CLAVE_ADMIN_INICIAL"
}
```

- **`Usuarios.Api`:**
```json
{
  "Jwt:Key": "CLAVE_SECRETA_COMPARTIDA_MINIMO_32_CARACTERES",
  "ServiceAuth:ApiKey": "CLAVE_INTERNA_ENTRE_SERVICIOS"
}
```

- **`Notificaciones.Api`:**
```json
{
  "Smtp:Password": "TU_CONTRASENA_DE_APLICACION_GMAIL",
  "ServiceAuth:ApiKey": "CLAVE_INTERNA_ENTRE_SERVICIOS"
}
```

---

### 3. Configurar Google Cloud (OpenID Connect)

1. Crear un proyecto en Google Cloud Console y configurar la pantalla de consentimiento OAuth (tipo **Externo**, agregando los correos de prueba en **Público → Usuarios de prueba**).
2. En **Clientes → Crear cliente → Aplicación web**, registrar:
   - **Orígenes autorizados de JavaScript:** `https://localhost:7252`
   - **URIs de redireccionamiento autorizados:** `https://localhost:7252/signin-google`
3. Copiar el `Client ID` generado en User Secrets de `Auth.Api` (nunca subir el archivo JSON descargado al repositorio).

---

### 4. Ejecutar los microservicios

1. Abrir `Notificaciones/Notificaciones.slnx` y ejecutar `Notificaciones.Api` (`https://localhost:7140` / `http://localhost:5046`).
2. Abrir `Usuarios/Usuarios.slnx` y ejecutar `Usuarios.Api` (`https://localhost:7055` / `http://localhost:5185`).
3. Abrir `Auth/Auth.slnx` y ejecutar `Auth.Api` (`https://localhost:7252` / `http://localhost:5238`).
4. Abrir el HTML mínimo en el navegador en `https://localhost:7252/index.html` para probar el flujo con Google y los enlaces de recuperación de contraseña.

---

### 5. Importar y ejecutar la colección de Postman

Abrir Postman y seleccionar la opción:

```text
Import
```

Importar el archivo ubicado en:

```text
Postman/Autonomo1AD.postman_collection.json
```

La colección contiene los **16 casos de prueba** exigidos (sin tokens ni secretos guardados):

1. `Registrar Cliente válido` (`POST /api/auth/register`)
2. `Registro duplicado o inválido` (`POST /api/auth/register`)
3. `Login local correcto` y `Login local erróneo` con bloqueo (`POST /api/auth/login`)
4. `Consultar perfil sin token` (`GET /api/perfiles/mi-perfil` → `401`)
5. `Cliente consulta perfil ajeno o ruta admin` (`403`)
6. `Login Admin`, `Admin cambia rol` y `Admin cambia estado` (`/api/admin/usuarios/...`)
7. `Login real con Google` (`POST /api/auth/google`)
8. `Rechazar token Google inválido` (`401`)
9. `Recuperación por correo real` (`POST /api/auth/forgot-password`)
10. `Restablecer con token válido` (`POST /api/auth/reset-password`)
11. `Token vencido, alterado o reutilizado` (`400`)
12. `Detener Usuarios.Api y registrar` (`503`, cuenta en `Pendiente`)
13. `Detener Notificaciones.Api y recuperar` (`200` genérico sin divulgar token)
14. `Simular latencia superior al Timeout` (`503` por cancelación de `HttpClient`)
15. `Consumir Notificaciones.Api sin autorización` (`POST /api/notificaciones/enviar` → `401`)
16. `Cambiar contraseña con actual incorrecta` (`POST /api/auth/change-password` → `400`)

*(Para las pruebas que requieren autenticación, iniciar sesión con los requests de Login y pegar el `token` JWT devuelto en la pestaña **Authorization → Bearer Token** del request correspondiente).*

---

## Orden de ejecución

```text
1. Iniciar SQL Server
        ↓
2. Ejecutar los 3 scripts de la carpeta SQL/
        ↓
3. Configurar User Secrets en Auth.Api, Usuarios.Api y Notificaciones.Api
        ↓
4. Ejecutar Notificaciones.Api (https://localhost:7140)
        ↓
5. Ejecutar Usuarios.Api (https://localhost:7055)
        ↓
6. Ejecutar Auth.Api (https://localhost:7252) y abrir index.html
        ↓
7. Importar Postman/Autonomo1AD.postman_collection.json y ejecutar los 16 casos
```

---

## Autor

**Estudiante:** Juan Nieto  
**Asignatura:** Aplicaciones Distribuidas  
**Paralelo:** Cuarto A Matutina
