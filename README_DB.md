##  Requisitos previos


- [.NET 8 SDK o superior](https://dotnet.microsoft.com/download)  
- Entity Framework Core Tools  

Si no tienes las herramientas de EF:

```bash
dotnet tool install --global dotnet-ef
```

---

##  1. Instalar dependencias

En la raíz del proyecto, ejecuta:

```bash
dotnet restore
```

Esto descargará todos los paquetes necesarios, incluyendo **Microsoft.EntityFrameworkCore.Sqlite**.

---

## 2. Crear la base de datos local

El archivo `.gitignore` evita subir `spotifydata.db` al repositorio.  
Cada desarrollador debe crear su propia base de datos local con los siguientes comandos:

```bash
dotnet ef migrations add InitialCreate
dotnet ef database update
```

Esto hará lo siguiente:

- Crea la migración inicial (`InitialCreate`)
- Genera automáticamente el archivo `spotifydata.db` en la raíz del proyecto

 **Si ya existe una base anterior y deseas regenerarla desde cero:**

```bash
rm spotifydata.db
dotnet ef database update
```

---

##  3. Estructura de la base de datos

SQLite generará una tabla llamada **`SongRecords`** con las siguientes columnas:

| Campo        | Tipo     | Descripción                              |
|---------------|----------|------------------------------------------|
| `Id`          | int (PK) | Identificador autoincremental            |
| `UserName`    | string   | Nombre del usuario autenticado           |
| `SongName`    | string   | Nombre de la canción top                 |
| `Artists`     | string   | Artista(s) principales                   |
| `SpotifyUrl`  | string   | URL pública de Spotify (opcional)        |
| `RetrievedAt` | datetime | Fecha y hora en que se guardó el registro|

---

## 4. Verificar que todo funcione

Inicia la aplicación normalmente:

```bash
dotnet run
```

Luego abre en tu navegador:

- `https://localhost:####/SpotifyAuth/TopSong` → Inicia sesión en Spotify y recupera la canción top.  
- `https://localhost:####/Records/Index` → Muestra el historial guardado en la base de datos.

Cada vez que un usuario consulta su canción top, se guarda automáticamente en SQLite.

---

## 5. Solución de problemas comunes

###  Error: “No executable found matching command dotnet-ef”
Instala la herramienta Entity Framework CLI:

```bash
dotnet tool install --global dotnet-ef
```

---

### Error: “SQLite Error: no such table: SongRecords”
Ejecuta nuevamente la actualización de la base:

```bash
dotnet ef database update
```

Esto crea la tabla si aún no existe.

---
