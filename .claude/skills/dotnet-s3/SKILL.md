---
name: dotnet-s3
description: "Armazenamento de arquivos em S3 ou compatível (AWS S3, DigitalOcean Spaces, MinIO, Cloudflare R2) em .NET 8+ com o AWSSDK.S3: S3Settings via IOptions com URL do serviço, bucket e pasta do projeto personalizáveis, Access Key/Secret Key como secrets guardados só nos arquivos .env, validação na subida, IS3AppService/S3AppService (upload, download, exists, delete, listagem, URL pública ou pré-assinada, upload direto por URL pré-assinada), proteção contra path traversal, mapeamento de erros e testes. Use para gravar e ler arquivos num bucket S3 num projeto .NET seguindo Clean Architecture."
allowed-tools: Read, Grep, Glob, Bash, Write, Edit, Task
user-invocable: true
---

# dotnet-s3 — armazenamento de arquivos em S3 em .NET

A integração usa o **SDK oficial `AWSSDK.S3`** (funciona com qualquer provedor compatível com S3 por meio
de `ServiceURL`). Encaixa nas camadas da skill `dotnet-architecture`
(DTO → Infra.Interfaces → Infra → Application; o Domain só usa a interface) e segue a skill `dotnet-env`
para os ambientes.

Três itens são **personalizáveis por projeto/ambiente** e três regras são **inegociáveis**:

| Personalizável | Chave | Exemplo |
|---|---|---|
| URL do serviço | `S3:ServiceUrl` | `https://nyc3.digitaloceanspaces.com` |
| Nome do bucket | `S3:BucketName` | `emagine-files` |
| Pasta do projeto | `S3:Folder` | `meu-projeto` → tudo fica em `meu-projeto/...` |

1. `AccessKey` e `SecretKey` são **secrets**: ficam **só nos arquivos `.env`** (`.env`, `.env.prod`),
   nunca no `appsettings*.json`, no código, em log ou no Git. As variáveis se chamam
   **`<NOME_DO_PROJETO>_S3_ACCESS_KEY`** e **`<NOME_DO_PROJETO>_S3_SECRET_KEY`**: troque
   `<NOME_DO_PROJETO>` pelo nome do projeto em UPPER_SNAKE_CASE (ex.: projeto `Meu.Projeto` →
   `MEU_PROJETO_S3_ACCESS_KEY`) em **todos** os lugares (`.env*`, `docker-compose*.yml`, `Program.cs`,
   pipeline, cluster e mensagens de erro). O mesmo nome é usado no `.env`, no GitHub Secret e no secret
   do cluster.
2. Todo objeto fica **dentro da pasta do projeto** (`S3:Folder`); o serviço monta a chave completa e
   rejeita caminhos que tentem sair dela.
3. O banco guarda **só a chave relativa** (ex.: `avatars/3f2a...c1.png`), nunca a URL nem a chave com a
   pasta — URL pré-assinada expira e bucket/pasta/URL mudam por ambiente.

## Entrada

Contexto opcional em `$ARGUMENTS` (ex.: "avatar do usuário", "anexos do pedido", "MinIO local",
"upload direto do frontend"). Sem argumentos, implemente as seções 1–7 e use-as no caso pedido.

## 0. Antes de começar

1. Leia a solução (`{Project}.DTO`, `.Infra.Interfaces`, `.Infra`, `.Application`), o `Startup.cs`/
   `Program.cs`, os `appsettings*.json`, os `.env*.example`, os `docker-compose*.yml` e o `.gitignore`.
   Se já houver armazenamento de arquivos, **evolua-o** em vez de duplicar.
2. Pergunte (ou leia do pedido) os três valores personalizáveis: **URL do serviço**, **bucket** e
   **pasta do projeto**. Se a pasta não for informada, use o nome do projeto em kebab-case.
3. Não use o zTools (legado) para upload de arquivos.
4. No provedor: crie o bucket e uma chave com acesso **restrito a esse bucket** (idealmente à pasta do
   projeto). Nunca use a chave root da conta.

## 1. Referência rápida por provedor

| Provedor | `ServiceUrl` | `Region` | `ForcePathStyle` | Observações |
|---|---|---|---|---|
| AWS S3 | `https://s3.{regiao}.amazonaws.com` | a do bucket (ex.: `sa-east-1`) | `false` | ACL costuma estar desligada no bucket (*Object Ownership*); use URL pré-assinada ou CloudFront |
| DigitalOcean Spaces | `https://{regiao}.digitaloceanspaces.com` | a do Space (ex.: `nyc3`) | `false` | Aceita ACL `public-read`; CDN em `https://{bucket}.{regiao}.cdn.digitaloceanspaces.com` |
| MinIO | `http://localhost:9000` (ou `http://minio:9000` no Docker) | `us-east-1` | **`true`** | Sem HTTPS local: a URL pré-assinada sai em `http` |
| Cloudflare R2 | `https://{account_id}.r2.cloudflarestorage.com` | `auto` | `false` | **Não** suporta ACL; acesso público só por domínio público do bucket (`PublicUrl`) |

Desde o `AWSSDK.S3` 3.7.410 (e no 4.x) o SDK calcula checksums por padrão, o que provedores compatíveis
podem recusar (`400`/`501` em `PutObject`). Por isso o cliente é criado com
`RequestChecksumCalculation`/`ResponseChecksumValidation` = `WHEN_REQUIRED` (seção 5).

## 2. Pacote

No projeto `{Project}.Infra` (o `S3AppService`) e no `{Project}.Application` (o registro do cliente):

```bash
dotnet add {Project}.Infra package AWSSDK.S3 --version 4.*
dotnet add {Project}.Application package AWSSDK.S3 --version 4.*
```

O código abaixo é para o **AWSSDK.S3 4.x** (propriedades anuláveis como `S3Object.Size`, coleções que
podem vir `null` e `GetPreSignedURLAsync`). Se o projeto já estiver no 3.7, ajuste esses pontos.

Para carregar o `.env` ao rodar fora do Docker (seção 6), no projeto da API:

```bash
dotnet add {Project}.API package DotNetEnv
```

O `{Project}.DTO`, o Domain e a interface **não** referenciam o AWSSDK.

## 3. DTO — `{Project}.DTO`

### `Settings/S3Settings.cs`

```csharp
namespace {Project}.DTO.Settings;

public class S3Settings
{
    public const string SECTION = "S3";

    /// <summary>Endpoint do serviço S3/compatível. Personalizável por ambiente.</summary>
    public string ServiceUrl { get; set; } = string.Empty;
    /// <summary>Região de assinatura (us-east-1, nyc3, auto...)</summary>
    public string Region { get; set; } = "us-east-1";
    /// <summary>Bucket. Personalizável por ambiente.</summary>
    public string BucketName { get; set; } = string.Empty;
    /// <summary>Pasta (prefixo) do projeto dentro do bucket. Todo objeto fica abaixo dela.</summary>
    public string Folder { get; set; } = string.Empty;
    /// <summary>true para MinIO (http://host/bucket/chave em vez de http://bucket.host/chave)</summary>
    public bool ForcePathStyle { get; set; }
    /// <summary>Base pública opcional (CDN/domínio público). Vazio = URLs pré-assinadas.</summary>
    public string PublicUrl { get; set; } = string.Empty;
    /// <summary>Grava com ACL public-read (só Spaces/MinIO/AWS com ACL habilitada; nunca no R2)</summary>
    public bool PublicRead { get; set; }
    public int PresignedUrlExpirationMinutes { get; set; } = 60;
    public int TimeoutSeconds { get; set; } = 100;

    /// <summary>SECRET: só nos arquivos .env (<NOME_DO_PROJETO>_S3_ACCESS_KEY). Nunca no appsettings nem no Git.</summary>
    public string AccessKey { get; set; } = string.Empty;
    /// <summary>SECRET: só nos arquivos .env (<NOME_DO_PROJETO>_S3_SECRET_KEY). Nunca no appsettings nem no Git.</summary>
    public string SecretKey { get; set; } = string.Empty;

    /// <summary>Pasta normalizada, sem barras nas pontas ("" se não houver)</summary>
    public string NormalizedFolder => Folder.Replace('\\', '/').Trim().Trim('/');

    public IEnumerable<string> Validate()
    {
        if (!Uri.TryCreate(ServiceUrl, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            yield return "S3:ServiceUrl é obrigatório e deve ser uma URL http(s) absoluta.";
        if (string.IsNullOrWhiteSpace(BucketName))
            yield return "S3:BucketName é obrigatório.";
        if (NormalizedFolder.Split('/').Any(s => s is "." or ".."))
            yield return "S3:Folder não pode conter '.' ou '..'.";
        if (!string.IsNullOrWhiteSpace(PublicUrl) && !Uri.TryCreate(PublicUrl, UriKind.Absolute, out _))
            yield return "S3:PublicUrl deve ser uma URL absoluta.";
        if (string.IsNullOrWhiteSpace(AccessKey))
            yield return "S3:AccessKey é obrigatório (defina <NOME_DO_PROJETO>_S3_ACCESS_KEY no arquivo .env).";
        if (string.IsNullOrWhiteSpace(SecretKey))
            yield return "S3:SecretKey é obrigatório (defina <NOME_DO_PROJETO>_S3_SECRET_KEY no arquivo .env).";
        if (PresignedUrlExpirationMinutes is < 1 or > 10080)
            yield return "S3:PresignedUrlExpirationMinutes deve estar entre 1 e 10080 (7 dias).";
    }
}
```

### `Storage/S3Dtos.cs`

```csharp
namespace {Project}.DTO.Storage;

/// <summary>Resultado do upload. Grave Key no banco (relativa à pasta do projeto).</summary>
public class S3UploadResult
{
    public string Key { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long Size { get; set; }
    public string? ETag { get; set; }
}

public class S3FileInfo
{
    /// <summary>Chave relativa à pasta do projeto</summary>
    public string Key { get; set; } = string.Empty;
    public long Size { get; set; }
    public DateTime? LastModified { get; set; }
}

/// <summary>Download: o chamador DEVE descartar (using) para liberar a conexão.</summary>
public sealed class S3DownloadResult : IAsyncDisposable, IDisposable
{
    public required Stream Content { get; init; }
    public string ContentType { get; init; } = "application/octet-stream";
    public long Size { get; init; }

    public void Dispose() => Content.Dispose();
    public ValueTask DisposeAsync() => Content.DisposeAsync();
}
```

## 4. Infra.Interfaces — `AppServices/IS3AppService.cs`

Toda `key` recebida e devolvida é **relativa à pasta do projeto**.

```csharp
using {Project}.DTO.Storage;

namespace {Project}.Infra.Interfaces.AppServices;

public interface IS3AppService
{
    /// <summary>Grava com nome único ({guid}.{ext}) em {Folder}/{subFolder}/. Devolve a chave relativa.</summary>
    Task<S3UploadResult> UploadAsync(Stream content, string fileName, string contentType,
        string? subFolder = null, CancellationToken cancellationToken = default);

    /// <summary>null se a chave não existir.</summary>
    Task<S3DownloadResult?> DownloadAsync(string key, CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Idempotente: apagar chave inexistente não é erro.</summary>
    Task DeleteAsync(string key, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<S3FileInfo>> ListAsync(string? subFolder = null, CancellationToken cancellationToken = default);

    /// <summary>URL de leitura: PublicUrl/{chave} se configurada; senão pré-assinada (GET).</summary>
    Task<string> GetUrlAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>URL pré-assinada (PUT) para o cliente enviar o arquivo direto ao bucket.</summary>
    Task<S3PresignedUpload> GetUploadUrlAsync(string fileName, string contentType, string? subFolder = null,
        CancellationToken cancellationToken = default);
}
```

Acrescente em `S3Dtos.cs`:

```csharp
public class S3PresignedUpload
{
    /// <summary>Chave relativa reservada: grave no banco após o cliente confirmar o envio</summary>
    public string Key { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    /// <summary>O cliente deve enviar exatamente este Content-Type no PUT</summary>
    public string ContentType { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
}
```

E a exceção (em `{Project}.DTO` ou no projeto de exceções compartilhado, conforme o padrão do projeto):

```csharp
using System.Net;

public class S3StorageException : Exception
{
    public HttpStatusCode? StatusCode { get; }
    public string? ErrorCode { get; }

    public S3StorageException(string message, HttpStatusCode? statusCode = null, string? errorCode = null,
        Exception? inner = null) : base(message, inner)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
    }

    public bool IsTransient => StatusCode is null || (int)StatusCode >= 500 || (int)StatusCode == 429;
}
```

## 5. Infra — `AppServices/S3AppService.cs`

```csharp
using System.Net;
using System.Text.RegularExpressions;
using Amazon.S3;
using Amazon.S3.Model;
using {Project}.DTO.Settings;
using {Project}.DTO.Storage;
using {Project}.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace {Project}.Infra.AppServices;

public partial class S3AppService : IS3AppService
{
    private readonly IAmazonS3 _s3;
    private readonly S3Settings _settings;
    private readonly ILogger<S3AppService> _logger;

    public S3AppService(IAmazonS3 s3, IOptions<S3Settings> settings, ILogger<S3AppService> logger)
    {
        _s3 = s3;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task<S3UploadResult> UploadAsync(Stream content, string fileName, string contentType,
        string? subFolder = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        var key = NewKey(fileName, subFolder);
        var request = new PutObjectRequest
        {
            BucketName = _settings.BucketName,
            Key = ToFullKey(key),
            InputStream = content,
            AutoCloseStream = false, // o stream pertence ao chamador
            ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType
        };
        if (_settings.PublicRead)
            request.CannedACL = S3CannedACL.PublicRead;

        var response = await ExecuteAsync(() => _s3.PutObjectAsync(request, cancellationToken), key);
        _logger.LogInformation("S3: arquivo {Key} gravado no bucket {Bucket}", request.Key, _settings.BucketName);

        return new S3UploadResult
        {
            Key = key,
            ContentType = request.ContentType,
            Size = content.CanSeek ? content.Length : 0,
            ETag = response.ETag
        };
    }

    public async Task<S3DownloadResult?> DownloadAsync(string key, CancellationToken cancellationToken = default)
    {
        var fullKey = ToFullKey(NormalizeKey(key));
        try
        {
            var response = await _s3.GetObjectAsync(_settings.BucketName, fullKey, cancellationToken);
            return new S3DownloadResult
            {
                Content = response.ResponseStream,
                ContentType = response.Headers.ContentType ?? "application/octet-stream",
                Size = response.ContentLength
            };
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
        catch (AmazonS3Exception ex)
        {
            throw Map(ex, key);
        }
    }

    public async Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
    {
        var fullKey = ToFullKey(NormalizeKey(key));
        try
        {
            await _s3.GetObjectMetadataAsync(_settings.BucketName, fullKey, cancellationToken);
            return true;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }
        catch (AmazonS3Exception ex)
        {
            throw Map(ex, key);
        }
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        var fullKey = ToFullKey(NormalizeKey(key));
        await ExecuteAsync(() => _s3.DeleteObjectAsync(_settings.BucketName, fullKey, cancellationToken), key);
        _logger.LogInformation("S3: arquivo {Key} removido", fullKey);
    }

    public async Task<IReadOnlyList<S3FileInfo>> ListAsync(string? subFolder = null, CancellationToken cancellationToken = default)
    {
        var relativePrefix = string.IsNullOrWhiteSpace(subFolder) ? string.Empty : NormalizeKey(subFolder) + "/";
        var request = new ListObjectsV2Request
        {
            BucketName = _settings.BucketName,
            Prefix = ToFullKey(relativePrefix)
        };

        var files = new List<S3FileInfo>();
        ListObjectsV2Response response;
        do
        {
            response = await ExecuteAsync(() => _s3.ListObjectsV2Async(request, cancellationToken), relativePrefix);
            // No AWSSDK 4.x coleções e números podem vir nulos
            foreach (var obj in response.S3Objects ?? [])
            {
                files.Add(new S3FileInfo
                {
                    Key = ToRelativeKey(obj.Key),
                    Size = obj.Size ?? 0,
                    LastModified = obj.LastModified
                });
            }
            request.ContinuationToken = response.NextContinuationToken;
        } while (response.IsTruncated == true);

        return files;
    }

    public async Task<string> GetUrlAsync(string key, CancellationToken cancellationToken = default)
    {
        var fullKey = ToFullKey(NormalizeKey(key));
        if (!string.IsNullOrWhiteSpace(_settings.PublicUrl))
        {
            var escaped = string.Join('/', fullKey.Split('/').Select(Uri.EscapeDataString));
            return $"{_settings.PublicUrl.TrimEnd('/')}/{escaped}";
        }

        return await _s3.GetPreSignedURLAsync(new GetPreSignedUrlRequest
        {
            BucketName = _settings.BucketName,
            Key = fullKey,
            Verb = HttpVerb.GET,
            Protocol = Protocol(),
            Expires = DateTime.UtcNow.AddMinutes(_settings.PresignedUrlExpirationMinutes)
        });
    }

    public async Task<S3PresignedUpload> GetUploadUrlAsync(string fileName, string contentType, string? subFolder = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(contentType))
            throw new ArgumentException("Informe o Content-Type do arquivo.", nameof(contentType));

        var key = NewKey(fileName, subFolder);
        var expiresAt = DateTime.UtcNow.AddMinutes(_settings.PresignedUrlExpirationMinutes);
        var url = await _s3.GetPreSignedURLAsync(new GetPreSignedUrlRequest
        {
            BucketName = _settings.BucketName,
            Key = ToFullKey(key),
            Verb = HttpVerb.PUT,
            ContentType = contentType,
            Protocol = Protocol(),
            Expires = expiresAt
        });
        return new S3PresignedUpload { Key = key, Url = url, ContentType = contentType, ExpiresAt = expiresAt };
    }

    // ---------- chaves ----------

    /// <summary>Gera {subFolder}/{guid}.{ext}: o nome enviado pelo usuário nunca vira chave.</summary>
    private static string NewKey(string fileName, string? subFolder)
    {
        var ext = Path.GetExtension(fileName ?? string.Empty).TrimStart('.').ToLowerInvariant();
        ext = SafeExtension().IsMatch(ext) ? "." + ext : string.Empty;
        var name = $"{Guid.NewGuid():N}{ext}";
        return string.IsNullOrWhiteSpace(subFolder) ? name : $"{NormalizeKey(subFolder)}/{name}";
    }

    /// <summary>Normaliza e rejeita qualquer tentativa de sair da pasta do projeto.</summary>
    private static string NormalizeKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("Chave do arquivo não informada.", nameof(key));

        var segments = key.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (segments.Length == 0 || segments.Any(s => s is "." or ".." || s.Any(char.IsControl)))
            throw new ArgumentException($"Chave inválida: '{key}'.", nameof(key));
        return string.Join('/', segments);
    }

    private string ToFullKey(string relativeKey)
    {
        var folder = _settings.NormalizedFolder;
        return string.IsNullOrEmpty(folder) ? relativeKey : $"{folder}/{relativeKey}";
    }

    private string ToRelativeKey(string fullKey)
    {
        var folder = _settings.NormalizedFolder;
        return string.IsNullOrEmpty(folder) ? fullKey : fullKey[(folder.Length + 1)..];
    }

    private Amazon.S3.Protocol Protocol() =>
        _settings.ServiceUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            ? Amazon.S3.Protocol.HTTP
            : Amazon.S3.Protocol.HTTPS;

    [GeneratedRegex("^[a-z0-9]{1,10}$")]
    private static partial Regex SafeExtension();

    // ---------- erros ----------

    private static async Task<T> ExecuteAsync<T>(Func<Task<T>> action, string key)
    {
        try
        {
            return await action();
        }
        catch (AmazonS3Exception ex)
        {
            throw Map(ex, key);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            throw new S3StorageException($"S3 indisponível: {ex.Message}", inner: ex);
        }
    }

    private static S3StorageException Map(AmazonS3Exception ex, string key) => ex.ErrorCode switch
    {
        "NoSuchBucket" => new("S3: bucket não encontrado (verifique S3:BucketName e S3:ServiceUrl).", ex.StatusCode, ex.ErrorCode, ex),
        "InvalidAccessKeyId" or "SignatureDoesNotMatch" =>
            new("S3: credenciais inválidas (verifique <NOME_DO_PROJETO>_S3_ACCESS_KEY/<NOME_DO_PROJETO>_S3_SECRET_KEY no .env e S3:Region).", ex.StatusCode, ex.ErrorCode, ex),
        "AccessDenied" => new("S3: acesso negado ao bucket/pasta (permissões da chave).", ex.StatusCode, ex.ErrorCode, ex),
        "AccessControlListNotSupported" =>
            new("S3: o bucket não aceita ACL; defina S3:PublicRead = false.", ex.StatusCode, ex.ErrorCode, ex),
        "NoSuchKey" => new($"S3: arquivo '{key}' não encontrado.", ex.StatusCode, ex.ErrorCode, ex),
        _ => new($"S3: HTTP {(int)ex.StatusCode} {ex.ErrorCode} {ex.Message}".Trim(), ex.StatusCode, ex.ErrorCode, ex)
    };
}
```

Arquivos grandes (centenas de MB): use `TransferUtility` (`Amazon.S3.Transfer`), que faz multipart
upload, ou prefira o upload direto pelo cliente com `GetUploadUrlAsync`.

## 6. Application — DI (`Startup.cs`)

```csharp
using Amazon.Runtime;
using Amazon.S3;
using Microsoft.Extensions.Options;

services.AddOptions<S3Settings>()
    .Bind(configuration.GetSection(S3Settings.SECTION))
    .ValidateOnStart();

// Falha na subida listando exatamente o que falta (ex.: <NOME_DO_PROJETO>_S3_ACCESS_KEY no .env)
services.AddSingleton<IValidateOptions<S3Settings>, S3SettingsValidator>();

services.AddSingleton<IAmazonS3>(sp =>
{
    var settings = sp.GetRequiredService<IOptions<S3Settings>>().Value;
    var config = new AmazonS3Config
    {
        ServiceURL = settings.ServiceUrl,
        AuthenticationRegion = settings.Region,
        ForcePathStyle = settings.ForcePathStyle,
        Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds),
        // Compatibilidade com Spaces/MinIO/R2 (checksums só quando a operação exigir)
        RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
        ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED
    };
    return new AmazonS3Client(new BasicAWSCredentials(settings.AccessKey, settings.SecretKey), config);
});

services.AddScoped<IS3AppService, S3AppService>();
```

```csharp
public sealed class S3SettingsValidator : IValidateOptions<S3Settings>
{
    public ValidateOptionsResult Validate(string? name, S3Settings options)
    {
        var errors = options.Validate().ToList();
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
```

O `IAmazonS3` é **singleton** (thread-safe e reaproveita conexões); nunca crie um `AmazonS3Client` por
requisição. Sem as chaves, a API **não sobe** e a mensagem diz qual variável do `.env` falta.

### Carregar o `.env` ao rodar fora do Docker (Development)

No Docker, o `docker-compose` injeta as variáveis do `.env`. Ao rodar pelo Visual Studio/`dotnet run`,
carregue o mesmo `.env` só em Development, no `Program.cs`, **antes** de `builder.Build()`:

```csharp
if (builder.Environment.IsDevelopment())
{
    // Procura o .env subindo a partir da pasta atual (raiz da solução)
    DotNetEnv.Env.TraversePath().NoClobber().Load();

    var secrets = new Dictionary<string, string?>();
    void MapSecret(string envName, string configKey)
    {
        var value = Environment.GetEnvironmentVariable(envName);
        if (!string.IsNullOrWhiteSpace(value))
            secrets[configKey] = value;
    }
    MapSecret("<NOME_DO_PROJETO>_S3_ACCESS_KEY", "S3:AccessKey");
    MapSecret("<NOME_DO_PROJETO>_S3_SECRET_KEY", "S3:SecretKey");
    builder.Configuration.AddInMemoryCollection(secrets);
}
```

Não use `AddEnvironmentVariables("PREFIX")` (regra da `dotnet-env`).

## 7. Configuração

### `appsettings.json` (estrutura, **secrets vazios**)

```json
"S3": {
  "ServiceUrl": "",
  "Region": "us-east-1",
  "BucketName": "",
  "Folder": "{projeto}",
  "ForcePathStyle": false,
  "PublicUrl": "",
  "PublicRead": false,
  "PresignedUrlExpirationMinutes": 60,
  "TimeoutSeconds": 100,
  "AccessKey": "",
  "SecretKey": ""
}
```

### Por ambiente (seguindo `dotnet-env`)

| Ambiente | URL / bucket / pasta | `AccessKey` / `SecretKey` |
|---|---|---|
| Development | `appsettings.Development.json` (ex.: MinIO local, pasta `{projeto}-dev`) | `.env` (carregado pelo `DotNetEnv`) |
| Docker | `.env` → `docker-compose.yml` | `.env` → `docker-compose.yml` |
| Production | `appsettings.Production.json` | `.env.prod` → `docker-compose-prod.yml` (ou secret do cluster) |

Use **pastas diferentes por ambiente** (ou buckets diferentes) para que Development nunca apague arquivos
de Produção.

### `.env` (Docker / Development — **não versionado**)

```env
# S3
S3_SERVICE_URL=http://minio:9000
S3_BUCKET_NAME=meu-bucket
S3_FOLDER=meu-projeto-docker
<NOME_DO_PROJETO>_S3_ACCESS_KEY=minioadmin
<NOME_DO_PROJETO>_S3_SECRET_KEY=minioadmin
```

### `.env.prod` (Production — **não versionado**, só secrets)

```env
# S3
<NOME_DO_PROJETO>_S3_ACCESS_KEY=DO00XXXXXXXXXXXXXXXX
<NOME_DO_PROJETO>_S3_SECRET_KEY=xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx
```

### `.env.example` / `.env.prod.example` (versionados, com placeholders)

```env
# S3
<NOME_DO_PROJETO>_S3_ACCESS_KEY=<ACCESS_KEY>
<NOME_DO_PROJETO>_S3_SECRET_KEY=<SECRET_KEY>
```

(no `.env.example` inclua também `S3_SERVICE_URL`, `S3_BUCKET_NAME` e `S3_FOLDER`.)

### `docker-compose.yml`

```yaml
  api:
    environment:
      S3__ServiceUrl: ${S3_SERVICE_URL}
      S3__BucketName: ${S3_BUCKET_NAME}
      S3__Folder: ${S3_FOLDER}
      S3__ForcePathStyle: "true"   # MinIO
      S3__AccessKey: ${<NOME_DO_PROJETO>_S3_ACCESS_KEY}
      S3__SecretKey: ${<NOME_DO_PROJETO>_S3_SECRET_KEY}

  # Opcional: MinIO local (console em http://localhost:9001)
  minio:
    image: minio/minio:latest
    command: server /data --console-address ":9001"
    ports:
      - "9000:9000"
      - "9001:9001"
    environment:
      MINIO_ROOT_USER: ${<NOME_DO_PROJETO>_S3_ACCESS_KEY}
      MINIO_ROOT_PASSWORD: ${<NOME_DO_PROJETO>_S3_SECRET_KEY}
    volumes:
      - minio_data:/data
    networks:
      - {projeto}-network

  # Cria o bucket na subida
  minio-init:
    image: minio/mc:latest
    depends_on:
      - minio
    entrypoint: >
      /bin/sh -c "
      until mc alias set local http://minio:9000 $${MINIO_ROOT_USER} $${MINIO_ROOT_PASSWORD}; do sleep 2; done;
      mc mb --ignore-existing local/${S3_BUCKET_NAME};
      "
    environment:
      MINIO_ROOT_USER: ${<NOME_DO_PROJETO>_S3_ACCESS_KEY}
      MINIO_ROOT_PASSWORD: ${<NOME_DO_PROJETO>_S3_SECRET_KEY}
    networks:
      - {projeto}-network
```

(acrescente `minio_data:` em `volumes:`; `MINIO_ROOT_PASSWORD` exige ao menos 8 caracteres.)

### `docker-compose-prod.yml`

```yaml
  api:
    environment:
      S3__AccessKey: ${<NOME_DO_PROJETO>_S3_ACCESS_KEY}
      S3__SecretKey: ${<NOME_DO_PROJETO>_S3_SECRET_KEY}
```

### Pipelines e cluster

- Deploy via SSH (`dotnet-env` / `deploy-prod.yml`): acrescente ao bloco do `.env.prod`
  `<NOME_DO_PROJETO>_S3_ACCESS_KEY=${{ secrets.<NOME_DO_PROJETO>_S3_ACCESS_KEY }}` e `<NOME_DO_PROJETO>_S3_SECRET_KEY=${{ secrets.<NOME_DO_PROJETO>_S3_SECRET_KEY }}` e crie os
  GitHub Secrets correspondentes.
- Cluster (`k8s-deploy`): secrets `<NOME_DO_PROJETO>_S3_ACCESS_KEY` → `S3__AccessKey` e `<NOME_DO_PROJETO>_S3_SECRET_KEY` →
  `S3__SecretKey`.
- `.gitignore` precisa ter `.env`, `.env.prod` e `.env.local` (confira; não duplique).

## 8. Uso no Domain e na API

O Domain valida o arquivo, chama a interface e grava **a chave relativa** na entidade.

```csharp
public class UserAvatarService : IUserAvatarService
{
    private static readonly string[] ALLOWED_TYPES = ["image/jpeg", "image/png", "image/webp"];
    private const long MAX_SIZE = 5 * 1024 * 1024;

    private readonly IS3AppService _s3;
    private readonly IUserRepository _users;

    public UserAvatarService(IS3AppService s3, IUserRepository users)
    {
        _s3 = s3;
        _users = users;
    }

    public async Task<string> UpdateAsync(long userId, Stream content, string fileName, string contentType,
        long size, CancellationToken cancellationToken = default)
    {
        if (!ALLOWED_TYPES.Contains(contentType))
            throw new ValidationException("Formato de imagem não permitido.");
        if (size is <= 0 or > MAX_SIZE)
            throw new ValidationException("A imagem deve ter até 5 MB.");

        var user = await _users.GetByIdAsync(userId) ?? throw new NotFoundException("Usuário não encontrado.");
        var previousKey = user.AvatarKey;

        var upload = await _s3.UploadAsync(content, fileName, contentType, "avatars", cancellationToken);
        user.AvatarKey = upload.Key;               // ex.: "avatars/3f2a...c1.png"
        await _users.UpdateAsync(user);

        if (!string.IsNullOrEmpty(previousKey))
            await _s3.DeleteAsync(previousKey, cancellationToken); // só depois de persistir a nova

        return await _s3.GetUrlAsync(upload.Key, cancellationToken);
    }
}
```

Controller (documentado conforme `dotnet-doc-controller`):

```csharp
[HttpPost("avatar")]
[RequestSizeLimit(5 * 1024 * 1024)]
public async Task<IActionResult> UploadAvatar(IFormFile file, CancellationToken cancellationToken)
{
    await using var stream = file.OpenReadStream();
    var url = await _avatarService.UpdateAsync(User.GetUserId(), stream, file.FileName, file.ContentType,
        file.Length, cancellationToken);
    return Ok(new { url });
}
```

- **Gere a URL na hora da leitura** (`GetUrlAsync`) ao montar o DTO de resposta; não persista URL.
- **Arquivo privado** (documentos, notas fiscais): deixe `PublicUrl` vazio e `PublicRead = false`; a URL
  pré-assinada expira em `PresignedUrlExpirationMinutes`. Para checar permissão a cada acesso, sirva por
  um endpoint que valida o usuário e devolve `File(download.Content, download.ContentType)`.
- **Upload direto do frontend:** a API valida tipo/tamanho e devolve `GetUploadUrlAsync`; o cliente faz
  `PUT` com o mesmo `Content-Type`; depois chama a API para confirmar, que verifica com `ExistsAsync`
  antes de gravar a chave. Configure CORS no bucket para a origem do frontend (`PUT`, `GET`).
- **Exclusão:** apague o objeto **depois** de remover/atualizar o registro no banco; falha ao apagar não
  deve desfazer a operação (registre e siga — o arquivo órfão é inofensivo).
- **Content-Type** vem do cliente: valide por lista permitida (e, se crítico, pelos bytes iniciais).

## 9. Testes (via `qa-developer` / `dotnet-test`)

Mocke `IAmazonS3` (Moq) e `IOptions<S3Settings>` com `Folder = "meu-projeto"` e `BucketName = "bucket"`.

- `UploadAsync` → `PutObjectAsync` com `BucketName = "bucket"`, `Key` começando por
  `meu-projeto/avatars/`, nome `{guid}.png` (o nome original **não** aparece) e `ContentType` repassado;
  resultado com chave **relativa** (`avatars/...`).
- `Folder` com barras (`"/meu-projeto/"`) ou vazio → chave sem barra dupla nem barra inicial.
- Chaves com `..`, `.`, `\..\` ou vazias → `ArgumentException` **sem** chamar o `IAmazonS3`.
- Extensão estranha (`.php%00`, muito longa) → chave sem extensão.
- `DownloadAsync`/`ExistsAsync` com `AmazonS3Exception` `404` → `null`/`false`.
- `ListAsync` com duas páginas (`IsTruncated`/`NextContinuationToken`) → junta tudo e devolve chaves
  sem a pasta.
- `GetUrlAsync` com `PublicUrl` → `{PublicUrl}/meu-projeto/{chave}` escapado; sem `PublicUrl` → chama
  `GetPreSignedURLAsync` com `Verb = GET` e expiração configurada.
- Erros `NoSuchBucket`, `InvalidAccessKeyId`, `AccessDenied` → `S3StorageException` com mensagem clara.
- `S3Settings.Validate()` → erro para URL inválida, bucket vazio, pasta com `..`, chaves vazias.
- Integração real (opcional, ignorada sem `<NOME_DO_PROJETO>_S3_ACCESS_KEY` no ambiente) contra MinIO em container
  (Testcontainers ou o `docker-compose`), numa pasta de teste apagada ao final.

## 10. Proibido

- `AccessKey`/`SecretKey` em `appsettings*.json`, no código, em `launchSettings.json`, em log, em
  mensagem de erro ou em qualquer arquivo versionado. Só `.env`/`.env.prod` (e secrets de pipeline/cluster).
- Usar o nome do arquivo enviado pelo usuário como chave, ou aceitar chave do cliente sem `NormalizeKey`.
- Gravar fora da pasta do projeto (`S3:Folder`) ou compartilhar a mesma pasta entre ambientes.
- Persistir URL (pública ou pré-assinada) no banco em vez da chave relativa.
- `new AmazonS3Client(...)` por requisição; referenciar o AWSSDK no Domain ou no DTO.
- `public-read` em arquivos com dados pessoais; ACL em bucket R2.
- Ler o arquivo inteiro em memória (`MemoryStream`/`byte[]`) quando dá para repassar o stream.
- Usar o zTools (legado) para armazenar arquivos.

## Checklist

- [ ] Pacote `AWSSDK.S3` em Infra/Application (e `DotNetEnv` na API para Development)
- [ ] `S3Settings` com `ServiceUrl`, `BucketName` e `Folder` personalizados por ambiente
- [ ] `AccessKey`/`SecretKey` vazios em todos os `appsettings*.json`; valores só em `.env`/`.env.prod`
- [ ] `.env.example`/`.env.prod.example` com `<NOME_DO_PROJETO>_S3_ACCESS_KEY`/`<NOME_DO_PROJETO>_S3_SECRET_KEY` de placeholder; `.env*` no `.gitignore`
- [ ] `docker-compose*.yml` mapeando `S3__AccessKey`/`S3__SecretKey` (e MinIO local, se for o caso)
- [ ] Validação na subida (`ValidateOnStart`) com mensagem dizendo qual variável falta
- [ ] `IAmazonS3` singleton com `ForcePathStyle`/`AuthenticationRegion` e checksums `WHEN_REQUIRED`
- [ ] `IS3AppService` em Infra.Interfaces; `S3AppService` em Infra com chaves relativas e `NormalizeKey`
- [ ] Banco guarda só a chave relativa; URL gerada na leitura
- [ ] Tipo e tamanho validados antes do upload
- [ ] Secrets no pipeline (`<NOME_DO_PROJETO>_S3_ACCESS_KEY`, `<NOME_DO_PROJETO>_S3_SECRET_KEY`) ou no cluster (`<NOME_DO_PROJETO>_S3_ACCESS_KEY`, `<NOME_DO_PROJETO>_S3_SECRET_KEY`)
- [ ] Testes com `IAmazonS3` mockado
