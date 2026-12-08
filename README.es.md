# AmiIptvParser

[English](README.md) | **Español**

[![CI](https://github.com/amian84/AmiIptvParser/actions/workflows/ci.yml/badge.svg)](https://github.com/amian84/AmiIptvParser/actions/workflows/ci.yml)

Analiza listas IPTV en formato M3U y M3U8. La librería tiene como destino `net10.0` y no escribe ninguna caché en disco. Su única dependencia de NuGet es `Microsoft.Extensions.Logging.Abstractions`. El argumento de logger de `PlaylistClient` es opcional.

- Lee una lista desde una cadena, un `TextReader`, un `Stream` o un archivo, y devuelve un `M3uPlaylist` inmutable.
- Cada `PlaylistEntry` expone su número, título, URL, `tvg-id`, `tvg-name`, `tvg-logo`, grupo, duración, tipo de contenido y todos los atributos de su línea `#EXTINF`.
- Clasifica las entradas como directo, película o episodio con las reglas por defecto, o conecta tu propio clasificador.
- Descarga una lista remota con `PlaylistClient`, que usa el `HttpClient` que le pases.

Licencia: [MIT](https://github.com/amian84/AmiIptvParser/blob/main/LICENSE).

## Contenido

- [Instalación](#instalación)
- [Inicio rápido](#inicio-rápido)
- [Analizar listas](#analizar-listas)
- [La lista y sus entradas](#la-lista-y-sus-entradas)
- [Clasificación del tipo de contenido](#clasificación-del-tipo-de-contenido)
- [Descargar una lista con PlaylistClient](#descargar-una-lista-con-playlistclient)
- [Filtrar y agrupar entradas](#filtrar-y-agrupar-entradas)
- [Errores](#errores)
- [Igualdad por valor](#igualdad-por-valor)
- [Migrar desde 0.0.x](#migrar-desde-00x)
- [Compilar y probar desde el código fuente](#compilar-y-probar-desde-el-código-fuente)
- [Licencia](#licencia)

## Instalación

```bash
dotnet add package AmiIptvParser
```

Requiere el SDK de .NET 10. La versión `1.0.0` del paquete se publica desde el tag de git `v1.0.0`. Hasta que se suba ese tag, nuget.org solo tiene `0.0.1` y `0.0.2`, que usan una API distinta. Consulta [docs/publishing.md](https://github.com/amian84/AmiIptvParser/blob/main/docs/publishing.md).

## Inicio rápido

```csharp
using AmiIptvParser;

var playlist = M3uParser.Parse(File.ReadAllText("channels.m3u"));
foreach (var channel in playlist.Entries.Live())
{
    Console.WriteLine($"{channel.Number}. {channel.Title}");
}

using var http = new HttpClient();
var remote = await new PlaylistClient(http).LoadAsync(new Uri("https://example.com/playlist.m3u"));
```

`PlaylistClient` usa el `HttpClient` que le pases. Configura los tiempos de espera y los handlers en ese cliente. Un estado HTTP que no sea de éxito lanza `HttpRequestException` y el cuerpo no se analiza.

`Movies()`, `Episodes()`, `Groups()` e `InGroup("News")` filtran la misma lista. Una entrada HLS `.m3u8` es `ContentKind.Live`. Las rutas Xtream `/movie/` y `/series/` son películas y episodios. Los títulos conservan las comas que forman parte del nombre.

## Analizar listas

`M3uParser` es una clase estática. No hay ninguna sobrecarga que reciba una ruta de archivo; abre el archivo y pasa su texto, un `TextReader` o un `Stream`.

### Desde una cadena

```csharp
using AmiIptvParser;

const string Text = """
    #EXTM3U
    #EXTINF:-1 tvg-id="news.one" group-title="News",News One
    http://example.test/news-one
    """;

M3uPlaylist playlist = M3uParser.Parse(Text);
Console.WriteLine(playlist.Entries.Length);
```

Si la cadena empieza por una marca de orden de bytes (`U+FEFF`), se ignora.

### Desde un TextReader

Quien llama es el dueño del reader y quien lo libera.

```csharp
using AmiIptvParser;

using var reader = new StreamReader("channels.m3u");
M3uPlaylist playlist = M3uParser.Parse(reader);
```

`StreamReader` elimina por sí mismo una marca de orden de bytes UTF-8. Un `TextReader` que no lo haga, como un `StringReader` sobre un texto que todavía empieza por `U+FEFF`, deja ese carácter delante de la primera línea, así que la cabecera `#EXTM3U` de esa línea no se reconoce y se pierden sus atributos de cabecera.

### Desde un stream o un archivo

Las sobrecargas de stream leen los bytes como UTF-8, detectan una marca de orden de bytes (UTF-8 y UTF-16) y no liberan el stream.

```csharp
using AmiIptvParser;

var cancellationToken = CancellationToken.None; // o un token de tu aplicación

await using var stream = File.OpenRead("channels.m3u");
M3uPlaylist playlist = await M3uParser.ParseAsync(stream, cancellationToken);
```

### Leer las entradas una a una

`ParseEntriesAsync` devuelve un `IAsyncEnumerable<PlaylistEntry>`, así que una lista grande se puede procesar sin mantener todas las entradas en memoria. No devuelve los atributos de cabecera; usa `ParseAsync` cuando los necesites.

```csharp
using AmiIptvParser;

var cancellationToken = CancellationToken.None; // o un token de tu aplicación

await using var stream = File.OpenRead("channels.m3u");
await foreach (var entry in M3uParser.ParseEntriesAsync(stream, cancellationToken))
{
    Console.WriteLine($"{entry.Number}: {entry.Title}");
}
```

Todas las sobrecargas de `Parse`, `ParseAsync` y `ParseEntriesAsync` tienen una variante que recibe un `IContentKindClassifier`. Consulta [Clasificación del tipo de contenido](#clasificación-del-tipo-de-contenido).

### Qué acepta y qué omite el parser

- `#EXTM3U` y `#EXTINF` se reconocen sin distinguir mayúsculas de minúsculas. Funcionan tanto los finales de línea LF como CRLF.
- Las entradas cuya línea `#EXTINF` no tiene atributos se conservan.
- El título es el texto que va después de la primera coma que está fuera de comillas, así que se conservan las comas dentro de atributos entrecomillados o dentro del propio título.
- Una línea de URL sin un `#EXTINF` previo se omite. Un `#EXTINF` seguido de otro `#EXTINF`, o que no tiene URL antes del final del archivo, se descarta.
- Otras directivas, como `#EXTVLCOPT`, se ignoran. Los atributos deben escribirse como `key="value"` con comillas dobles; los atributos sin comillas se ignoran.
- Las URL de las entradas pueden ser relativas.

## La lista y sus entradas

`M3uPlaylist` tiene dos propiedades de solo lectura:

| Propiedad | Tipo | Descripción |
| --- | --- | --- |
| `Entries` | `ImmutableArray<PlaylistEntry>` | Entradas en el orden del archivo. |
| `HeaderAttributes` | `ImmutableDictionary<string, string>` | Atributos de la línea `#EXTM3U`, como `url-tvg`. Vacío cuando la cabecera no tiene ninguno. |

`PlaylistEntry` tiene estas propiedades de solo lectura:

| Propiedad | Tipo | Descripción |
| --- | --- | --- |
| `Number` | `int` | Posición en la lista, empezando en 1. |
| `Title` | `string` | Título visible, el texto que va después de la primera coma fuera de comillas. |
| `Url` | `Uri` | URI del stream o del contenido. Puede ser relativa. |
| `TvgId` | `string?` | Atributo `tvg-id`, o `null` si falta o está en blanco. |
| `TvgName` | `string?` | Atributo `tvg-name`, o `null` si falta o está en blanco. |
| `LogoUrl` | `string?` | Atributo `tvg-logo`, o `null` si falta o está en blanco. |
| `Group` | `string?` | Atributo `group-title`, o el valor de `#EXTGRP` que precedía a la entrada. Si están los dos, gana `group-title`. |
| `Duration` | `TimeSpan?` | Duración declarada en `#EXTINF`, en segundos. `null` cuando la duración es negativa (el marcador habitual de directo, `-1`) o falta. |
| `Kind` | `ContentKind` | `Live`, `Movie` o `Episode`, asignado por el clasificador activo. |
| `Attributes` | `ImmutableDictionary<string, string>` | Todos los atributos `key="value"` de la línea `#EXTINF`. |

Las claves de los atributos, tanto en `Attributes` como en `HeaderAttributes`, se guardan en minúsculas; los valores se conservan tal como están escritos. Busca las claves en minúsculas. Si una clave aparece más de una vez, gana el último valor.

```csharp
using AmiIptvParser;

var playlist = M3uParser.Parse("""
    #EXTM3U url-tvg="http://example.test/epg.xml"
    #EXTINF:-1 TVG-ID="news.one" tvg-logo="http://example.test/news.png" GROUP-TITLE="News" catchup="append",News One
    http://example.test/news-one
    """);

if (playlist.HeaderAttributes.TryGetValue("url-tvg", out var epgUrl))
{
    Console.WriteLine($"EPG: {epgUrl}");
}

foreach (var entry in playlist.Entries)
{
    Console.WriteLine($"{entry.Number}. {entry.Title} [{entry.Group}] {entry.Kind}");
    Console.WriteLine($"  tvg-id: {entry.TvgId}, logo: {entry.LogoUrl}");

    // Other attributes are only in the dictionary, with lowercase keys.
    if (entry.Attributes.TryGetValue("catchup", out var catchup))
    {
        Console.WriteLine($"  catchup: {catchup}");
    }
}
```

`#EXTGRP` solo se aplica a la siguiente entrada.

## Clasificación del tipo de contenido

`ContentKind` tiene tres valores: `Live`, `Movie` y `Episode`. Cuando no pasas un clasificador, el parser usa `DefaultContentKindClassifier`, que comprueba la URL y el título de la entrada en este orden:

1. Un segmento de ruta `series` (sin tener en cuenta la query string) es `Episode`.
2. Un segmento de ruta `movie` es `Movie`.
3. Una extensión `.m3u8` es `Live`.
4. Una extensión de contenedor de vídeo (`.mkv`, `.avi`, `.mp4`, `.m4v`, `.mov`, `.wmv`, `.flv`, `.webm`, `.mpg`, `.mpeg`) es `Movie`, o `Episode` cuando el título contiene un token `SxxEyy` como `S01E02`.
5. Cualquier otra cosa, incluido `.ts`, es `Live`.

La comprobación de la extensión no distingue mayúsculas de minúsculas.

Para usar tus propias reglas, implementa `IContentKindClassifier` y pásalo al parser. `Classify` recibe la entrada antes de que se le asigne el tipo, así que su `Kind` actual es `Live` y se puede ignorar.

```csharp
using AmiIptvParser;

var playlist = M3uParser.Parse(File.ReadAllText("channels.m3u"), new RadioAwareClassifier());
foreach (var entry in playlist.Entries)
{
    Console.WriteLine($"{entry.Title}: {entry.Kind}");
}

public sealed class RadioAwareClassifier : IContentKindClassifier
{
    private readonly DefaultContentKindClassifier _default = new();

    public ContentKind Classify(PlaylistEntry entry)
    {
        // Providers mark radio stations with radio="true" on the #EXTINF line.
        if (entry.Attributes.TryGetValue("radio", out var radio) && radio == "true")
        {
            return ContentKind.Live;
        }

        return _default.Classify(entry);
    }
}
```

`PlaylistClient` no tiene ningún parámetro de clasificador y siempre usa `DefaultContentKindClassifier`. Para descargar una lista y clasificarla tú mismo, lee el stream de la respuesta con `HttpClient` y pásalo a `M3uParser.ParseAsync(stream, classifier, cancellationToken)`.

## Descargar una lista con PlaylistClient

`PlaylistClient` envía una petición GET con el `HttpClient` que le pases y analiza el cuerpo de la respuesta como M3U. Tú eres el dueño del `HttpClient` y quien lo libera; los tiempos de espera, los proxies y los handlers pertenecen a ese cliente. `PlaylistClient` no guarda las listas en una caché en disco.

La petición lleva `Accept: */*` y un `User-Agent`. El User-Agent por defecto es `PlaylistClient.DefaultUserAgent` (`AmiIptvParser/1.0`). Algunos servidores Xtream rechazan las peticiones que no llevan un User-Agent que reconozcan, así que configura el tuyo con `PlaylistClientOptions` cuando haga falta. El constructor rechaza un User-Agent en blanco o que contenga saltos de línea.

```csharp
using AmiIptvParser;

using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
var options = new PlaylistClientOptions("VLC/3.0.20 LibVLC/3.0.20");
var client = new PlaylistClient(http, options);

using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
M3uPlaylist playlist = await client.LoadAsync(
    new Uri("https://example.com/get.php?type=m3u_plus"),
    cancellation.Token);

Console.WriteLine($"{playlist.Entries.Length} entries");
```

La URL de la lista debe ser absoluta.

El tercer argumento del constructor es un `ILogger<PlaylistClient>` opcional. El cliente registra el host desde el que carga y el número de entradas, nunca la URL completa de la lista, así que las credenciales incrustadas en las URL de Xtream no llegan a los logs.

```csharp
using AmiIptvParser;
using Microsoft.Extensions.Logging;

// HttpClient and ILogger<PlaylistClient> can come from dependency injection.
public sealed class PlaylistLoader(HttpClient httpClient, ILogger<PlaylistClient> logger)
{
    private readonly PlaylistClient _client = new(httpClient, logger: logger);

    public Task<M3uPlaylist> LoadAsync(Uri url, CancellationToken cancellationToken = default)
        => _client.LoadAsync(url, cancellationToken);
}
```

## Filtrar y agrupar entradas

`PlaylistEntryExtensions` añade métodos de extensión sobre cualquier `IEnumerable<PlaylistEntry>`, incluido `playlist.Entries`. Mantienen el orden original y se evalúan de forma diferida.

| Método | Devuelve |
| --- | --- |
| `Live()` | Entradas cuyo `Kind` es `ContentKind.Live`. |
| `Movies()` | Entradas cuyo `Kind` es `ContentKind.Movie`. |
| `Episodes()` | Entradas cuyo `Kind` es `ContentKind.Episode`. |
| `Groups()` | Nombres de grupo distintos y no vacíos, en el orden en que aparecen por primera vez. |
| `InGroup(group)` | Entradas cuyo `Group` es igual a `group`. La comparación es ordinal y distingue mayúsculas de minúsculas. `group` no puede estar en blanco. |

```csharp
using AmiIptvParser;

var playlist = M3uParser.Parse(File.ReadAllText("channels.m3u"));

Console.WriteLine($"Live: {playlist.Entries.Live().Count()}");
Console.WriteLine($"Movies: {playlist.Entries.Movies().Count()}");
Console.WriteLine($"Episodes: {playlist.Entries.Episodes().Count()}");

foreach (var group in playlist.Entries.Groups())
{
    var count = playlist.Entries.InGroup(group).Count();
    Console.WriteLine($"{group}: {count}");
}

foreach (var movie in playlist.Entries.Movies().InGroup("Movies"))
{
    Console.WriteLine(movie.Title);
}
```

## Errores

| Excepción | Cuándo |
| --- | --- |
| `PlaylistFormatException` | La URL de una entrada no se puede interpretar como URI, o una duración no cabe en `TimeSpan`. Si la URI no es válida, el mensaje indica el número de la entrada. |
| `HttpRequestException` | `PlaylistClient.LoadAsync` recibió un estado HTTP que no es de éxito. El cuerpo no se analiza. `StatusCode` contiene el estado. |
| `OperationCanceledException` | Se canceló el token de cancelación durante un análisis o una descarga. |
| `ArgumentNullException` | Un argumento obligatorio, como el contenido, el reader, el stream, el clasificador, el `HttpClient` o la URL, es `null`. |
| `ArgumentException` | `PlaylistClient.LoadAsync` recibió una URL relativa, el User-Agent está en blanco o contiene saltos de línea, o `InGroup` recibió un grupo en blanco. |

El parser es tolerante con las listas incompletas: las líneas `#EXTINF` sin URL y las líneas de URL sin `#EXTINF` se omiten en lugar de lanzar una excepción. Un texto que no es M3U en absoluto, como una página de error HTML, se analiza como una lista vacía.

```csharp
using AmiIptvParser;

using var http = new HttpClient();
var client = new PlaylistClient(http);

try
{
    var playlist = await client.LoadAsync(new Uri("https://example.com/playlist.m3u"));
    Console.WriteLine($"{playlist.Entries.Length} entries");
}
catch (HttpRequestException ex)
{
    Console.WriteLine($"Download failed: {(int?)ex.StatusCode} {ex.Message}");
}
catch (PlaylistFormatException ex)
{
    Console.WriteLine($"Invalid playlist: {ex.Message}");
}
```

## Igualdad por valor

`M3uPlaylist`, `PlaylistEntry` y `PlaylistClientOptions` son records con propiedades de solo lectura. `M3uPlaylist` y `PlaylistEntry` comparan sus colecciones por contenido: dos listas analizadas a partir del mismo texto son iguales y tienen el mismo código hash, aunque sus arrays de entradas y sus diccionarios de atributos sean instancias distintas. El orden de los atributos dentro de un diccionario no importa. Las entradas se comparan en orden, así que dos listas con las mismas entradas en distinto orden no son iguales.

```csharp
using AmiIptvParser;

var first = M3uParser.Parse(File.ReadAllText("channels.m3u"));
var second = M3uParser.Parse(File.ReadAllText("channels-copy.m3u"));

if (first == second)
{
    Console.WriteLine("The playlists have the same content.");
}
```

## Migrar desde 0.0.x

La 1.0 es una API nueva. `AmiParser`, la caché en disco y la dependencia de PlaylistsNET han desaparecido. No hay ninguna capa de compatibilidad. Los detalles están en [CHANGELOG.md](https://github.com/amian84/AmiIptvParser/blob/main/CHANGELOG.md).

- Sustituye `AmiParser.ProcessListSync` y `AmiParser.ProcessListAsync` por `M3uParser` si ya tienes el texto, o por `PlaylistClient` si hay que descargar la lista.
- La fachada estática mantenía una lista global para todo el proceso. En la 1.0 guardas tú el `M3uPlaylist` que devuelve el parser o el cliente.
- El historial de visionado, las posiciones para reanudar y una caché en disco, si todavía los quieres, corresponden a tu aplicación.
- Un texto de lista no válido lanza `PlaylistFormatException`. Los códigos de error enteros (`5001`, `5002`, `5005`, `580`) han desaparecido.
- El framework de destino es solo `net10.0`, y la licencia es MIT.

## Compilar y probar desde el código fuente

```bash
git clone https://github.com/amian84/AmiIptvParser.git
cd AmiIptvParser
dotnet build AmiIptvParser.slnx -c Release
dotnet test AmiIptvParser.slnx -c Release
dotnet pack AmiIptvParser/AmiIptvParser.csproj -c Release -o artifacts
```

Los tests usan listas de prueba embebidas y un handler HTTP falso, así que no necesitan acceso a la red. La versión del paquete sale de los tags de git; consulta [docs/publishing.md](https://github.com/amian84/AmiIptvParser/blob/main/docs/publishing.md).

## Licencia

[MIT](https://github.com/amian84/AmiIptvParser/blob/main/LICENSE) © 2022-2026 David Amian.
