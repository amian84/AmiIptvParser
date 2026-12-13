# AmiIptvParser

[English](README.md) | **Español**

[![CI](https://github.com/amian84/AmiIptvParser/actions/workflows/ci.yml/badge.svg)](https://github.com/amian84/AmiIptvParser/actions/workflows/ci.yml)

Analiza listas IPTV en formato M3U y M3U8 y consúltalas como un catálogo procesado: canales repetidos agrupados en elementos con variantes, separadores y grupos de adultos filtrados, episodios agrupados en series y consultas por ventana para listas grandes. La librería tiene como destino `net10.0`; exporta la lista procesada como JSON para la copia local de la aplicación, pero dónde vive ese fichero y cuándo se refresca es cosa de la aplicación. Su única dependencia de NuGet es `Microsoft.Extensions.Logging.Abstractions`. Los argumentos de logger de `PlaylistClient` y `PlaylistLoader` son opcionales.

- Lee una lista desde una cadena, un `TextReader`, un `Stream` o un archivo, y devuelve un `M3uPlaylist` inmutable.
- Cada `PlaylistEntry` expone su número, título, URL, `tvg-id`, `tvg-name`, `tvg-logo`, grupo, duración, tipo de contenido y todos los atributos de su línea `#EXTINF`.
- Clasifica las entradas como directo, película o episodio con las reglas por defecto, o conecta tu propio clasificador.
- Descarga una lista remota con `PlaylistClient`, que usa el `HttpClient` que le pases.
- Carga un `PlaylistCatalog` desde una URL o desde el JSON que exportó un catálogo, y consúltalo por tipo, grupo y búsqueda en ventanas (`Skip`/`Take`) en vez de materializar la lista entera.

Licencia: [MIT](https://github.com/amian84/AmiIptvParser/blob/main/LICENSE).

## Contenido

- [Instalación](#instalación)
- [Inicio rápido](#inicio-rápido)
- [Analizar listas](#analizar-listas)
- [La lista y sus entradas](#la-lista-y-sus-entradas)
- [Clasificación del tipo de contenido](#clasificación-del-tipo-de-contenido)
- [Descargar una lista con PlaylistClient](#descargar-una-lista-con-playlistclient)
- [Filtrar y agrupar entradas](#filtrar-y-agrupar-entradas)
- [El catálogo: agrupación, filtros y consultas por ventana](#el-catálogo-agrupación-filtros-y-consultas-por-ventana)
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

Igual que las sobrecargas de cadena y de stream, `Parse(TextReader)` ignora una marca de orden de bytes (`U+FEFF`) al principio de la primera línea, así que los atributos de cabecera de la línea `#EXTM3U` se conservan aunque el reader no elimine la marca por sí mismo.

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
- Una entrada vacía o formada solo por espacios en blanco es una lista vacía.
- Una entrada que tiene contenido pero ni cabecera `#EXTM3U` ni ninguna entrada, como una página de error HTML, no es M3U y lanza `PlaylistFormatException`. Con `ParseEntriesAsync` la excepción se lanza cuando la enumeración llega al final de la entrada.

## La lista y sus entradas

`M3uPlaylist` tiene dos propiedades. Se asignan al crear la lista y se pueden cambiar en una copia con una expresión `with` (consulta [Igualdad por valor](#igualdad-por-valor)):

| Propiedad | Tipo | Descripción |
| --- | --- | --- |
| `Entries` | `ImmutableArray<PlaylistEntry>` | Entradas en el orden del archivo. |
| `HeaderAttributes` | `ImmutableDictionary<string, string>` | Atributos de la línea `#EXTM3U`, como `url-tvg`. Vacío cuando la cabecera no tiene ninguno. |

`PlaylistEntry` tiene estas propiedades, que también se asignan al crear la entrada y se pueden cambiar en una copia con `with`:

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

var classifier = new RadioAwareClassifier();

// Text you already have.
var playlist = M3uParser.Parse(File.ReadAllText("channels.m3u"), classifier);
foreach (var entry in playlist.Entries)
{
    Console.WriteLine($"{entry.Title}: {entry.Kind}");
}

// A playlist you download.
using var http = new HttpClient();
var options = new PlaylistClientOptions(PlaylistClient.DefaultUserAgent) { Classifier = classifier };
var remote = await new PlaylistClient(http, options).LoadAsync(new Uri("https://example.com/playlist.m3u"));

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

`PlaylistClient` usa `PlaylistClientOptions.Classifier` para cada entrada que analiza. Por defecto es `DefaultContentKindClassifier`. El valor no puede ser `null`.

## Descargar una lista con PlaylistClient

`PlaylistClient` envía una petición GET con el `HttpClient` que le pases y analiza el cuerpo de la respuesta como M3U. Tú eres el dueño del `HttpClient` y quien lo libera; los tiempos de espera, los proxies y los handlers pertenecen a ese cliente. `PlaylistClient` no guarda las listas en una caché en disco.

La petición lleva `Accept: */*` y un `User-Agent`. El User-Agent por defecto es `PlaylistClient.DefaultUserAgent` (`AmiIptvParser/1.0`). Algunos servidores Xtream rechazan las peticiones que no llevan un User-Agent que reconozcan, así que configura el tuyo con `PlaylistClientOptions` cuando haga falta. Ese mismo objeto de opciones lleva el `Classifier` descrito arriba. El constructor rechaza un User-Agent en blanco o que contenga saltos de línea.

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

## El catálogo: agrupación, filtros y consultas por ventana

`PlaylistCatalog` es la lista procesada que comparten todas las aplicaciones: agrupa los canales repetidos en un solo elemento con variantes («La 1 HD 1080», «La 1 HD» y «La 1 SD» son un elemento), oculta las entradas separadoras y, si se le pide, los grupos de contenido para adultos, agrupa los episodios en series con temporadas y responde consultas por ventana para que la aplicación solo cree sus objetos de fila para los elementos que se ven, en vez de uno por cada entrada de una lista que puede tener cientos de miles.

`PlaylistLoader` carga el catálogo. Cuándo refrescar lo decide la aplicación: llama a la sobrecarga de URL para descargar y analizar, o a la de JSON para entrar con su copia local. El catálogo exporta esa copia como JSON (`ExportJson`); dónde vive el fichero es cosa de la aplicación. La exportación lleva la fecha de carga (`LoadedAt`), para que la aplicación sepa si su copia está caducada.

```csharp
using AmiIptvParser;

using var http = new HttpClient();
var loader = new PlaylistLoader(http);
var options = new PlaylistCatalogOptions { HideAdultContent = true };

// Refrescar: descargar y analizar. Después guardar la copia local.
PlaylistCatalog catalog = await loader.LoadAsync(new Uri("https://example.com/playlist.m3u"), options);
await File.WriteAllTextAsync("playlist-cache.json", catalog.ExportJson());

// Siguiente arranque: entrar con la copia local, sin volver a analizar el M3U.
catalog = await PlaylistLoader.LoadJsonFileAsync("playlist-cache.json", options);

foreach (var group in catalog.Groups(ContentKind.Live))
{
    Console.WriteLine(group);
}

// Una ventana de un grupo, según se hace scroll: 40 elementos cada vez.
PlaylistPage page = catalog.Query(new PlaylistQuery
{
    Kind = ContentKind.Live,
    Group = "Spain",
    SearchText = "la 1",
    Skip = 0,
    Take = 40,
});
Console.WriteLine($"{page.Items.Length} de {page.TotalCount}");
foreach (PlaylistItem item in page.Items)
{
    Console.WriteLine(item.Entry.Title);
    if (item.HasVariants)
    {
        Console.WriteLine(string.Join(", ", item.VariantLabels));
    }
}

// Series, agrupadas desde los episodios y ordenadas por título.
SeriesPage series = catalog.QuerySeries(new SeriesQuery { Take = 40 });
foreach (SeriesItem show in series.Items)
{
    Console.WriteLine($"{show.Title}: {show.EpisodeCount} episodios");
}
```

La configuración de visualización vive en los ajustes de la aplicación y llega al catálogo como `PlaylistCatalogOptions`: `GroupRepeatedChannels` (por defecto true), `HideSeparators` (por defecto true) y `HideAdultContent` (por defecto false). `HideAdultContent` mira solo el nombre del grupo: las entradas de un grupo de adultos (por ejemplo `XXX` o `Adultos`) se ocultan, pero una entrada con título de adultos dentro de un grupo que no lo es sigue visible. Las series se agrupan dentro de su grupo, como los canales: la misma serie en dos grupos queda como dos elementos. El filtrado corre antes de la agrupación, así que una búsqueda o un predicado de la aplicación (`PlaylistQuery.Filter`, por ejemplo «es favorito») que case con cualquier variante hace aparecer el elemento, representado por su primera variante que casa, y el elemento lleva solo las variantes que casan con el filtro (buscar «SD» devuelve el canal solo con su variante SD). `PlaylistQuery.SortOrder` mantiene el orden de la lista por defecto y puede ordenar por título, sin distinguir mayúsculas ni tildes.

Las reglas de agrupación también son públicas por separado: `ChannelGrouping.GroupKey` y `ChannelGrouping.VariantLabels`, `ChannelSeparators.IsSeparator`, `AdultContentFilter.IsAdultGroup`, y `SeriesGrouping.BaseTitle`, `SeasonNumber` y `EpisodeNumber`.

## Errores

| Excepción | Cuándo |
| --- | --- |
| `PlaylistFormatException` | El JSON exportado que se pasa a `PlaylistLoader.FromJson`, `LoadJsonAsync` o `LoadJsonFileAsync` no se puede leer, tiene una versión no soportada o guarda una entrada no utilizable. También cuando la entrada tiene contenido pero ni cabecera `#EXTM3U` ni ninguna entrada (una página de error HTML, por ejemplo), la URL de una entrada no se puede interpretar como URI, o una duración no cabe en `TimeSpan`. Los mensajes de una URI no válida y de una duración demasiado grande indican el número de la entrada. |
| `HttpRequestException` | `PlaylistClient.LoadAsync` recibió un estado HTTP que no es de éxito. El cuerpo no se analiza. `StatusCode` contiene el estado. |
| `OperationCanceledException` | Se canceló el token de cancelación durante un análisis o una descarga. |
| `ArgumentNullException` | Un argumento obligatorio, como el contenido, el reader, el stream, el clasificador, el `HttpClient` o la URL, es `null`, o un `with` o un inicializador asigna `null` a `Title`, `Url`, `Attributes`, `HeaderAttributes`, `UserAgent` o `Classifier`. |
| `ArgumentOutOfRangeException` | Una consulta al catálogo recibió un `Skip` negativo, un `Take` no positivo un `ContentKind` desconocido o un `PlaylistSortOrder` desconocido. |
| `ArgumentException` | `PlaylistClient.LoadAsync` recibió una URL relativa, el User-Agent está en blanco o contiene saltos de línea, `InGroup` recibió un grupo en blanco, o un `with` o un inicializador asigna un array por defecto a `M3uPlaylist.Entries`. |

El parser es tolerante con las listas incompletas: las líneas `#EXTINF` sin URL y las líneas de URL sin `#EXTINF` se omiten en lugar de lanzar una excepción, y una entrada vacía o formada solo por espacios en blanco es una lista vacía. Un texto que no es M3U en absoluto, como una página de error HTML, lanza `PlaylistFormatException`, tanto si viene de `M3uParser` como de una respuesta `200 OK` en `PlaylistClient.LoadAsync`.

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

`M3uPlaylist`, `PlaylistEntry` y `PlaylistClientOptions` son records. Sus propiedades son de solo inicialización, así que puedes crear una copia modificada con una expresión `with`. `M3uPlaylist` y `PlaylistEntry` comparan sus colecciones por contenido: dos listas analizadas a partir del mismo texto son iguales y tienen el mismo código hash, aunque sus arrays de entradas y sus diccionarios de atributos sean instancias distintas. El orden de los atributos dentro de un diccionario no importa. Las entradas se comparan en orden, así que dos listas con las mismas entradas en distinto orden no son iguales.

```csharp
using AmiIptvParser;

var first = M3uParser.Parse(File.ReadAllText("channels.m3u"));
var second = M3uParser.Parse(File.ReadAllText("channels-copy.m3u"));

if (first == second)
{
    Console.WriteLine("The playlists have the same content.");
}
```

Las propiedades que no admiten `null` conservan sus garantías en una copia: asignar `null` a `Title`, `Url` o `Attributes`, o un array por defecto a `M3uPlaylist.Entries`, lanza una excepción. Las que admiten `null` (`TvgId`, `TvgName`, `LogoUrl`, `Group`, `Duration`) sí se pueden poner a `null`.

```csharp
using System.Collections.Immutable;
using AmiIptvParser;

var playlist = M3uParser.Parse(File.ReadAllText("channels.m3u"));

// Rename the first entry and drop its group, without touching the original.
var entry = playlist.Entries[0] with { Title = "Renamed", Group = null };

// Swap one entry in a copy of the playlist.
var edited = playlist with { Entries = playlist.Entries.SetItem(0, entry) };

Console.WriteLine(edited == playlist); // False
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
