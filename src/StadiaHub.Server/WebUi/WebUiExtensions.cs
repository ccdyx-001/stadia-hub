using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using StadiaHub.Server.Common;
using StadiaHub.Server.Configuration;
using StadiaHub.Server.Models;

namespace StadiaHub.Server.WebUi;

/// <summary>
/// Serves the zero-build web UI straight from src/StadiaHub.Web/public: static
/// assets with explicit MIME types and cache policy, SPA history fallback to
/// index.html for extension-less GET routes, and JSON 404/405 bodies for
/// unknown /api routes (so the UI can detect optional capabilities).
/// </summary>
public static class WebUiExtensions
{
    private static readonly Regex HashedAssetRegex =
        new(@"[.\-][0-9a-fA-F]{8,}\.[A-Za-z0-9]+$", RegexOptions.Compiled);

    public static void UseStadiaHubWebUi(this WebApplication app, RuntimePaths paths)
    {
        // API responses must never be cached by the browser; SSE sets its own header.
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/api") &&
                !context.Request.Path.StartsWithSegments("/api/stream"))
            {
                context.Response.OnStarting(static state =>
                {
                    ((HttpResponse)state).Headers.CacheControl = "no-store";
                    return Task.CompletedTask;
                }, context.Response);
            }
            await next();
        });

        string webRoot = paths.WebRoot;
        if (Directory.Exists(webRoot))
        {
            var provider = new PhysicalFileProvider(webRoot);
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = provider,
                ContentTypeProvider = BuildContentTypeProvider(),
                ServeUnknownFileTypes = true,
                DefaultContentType = "application/octet-stream",
                OnPrepareResponse = ctx => ApplyCacheHeaders(ctx.Context, ctx.File.Name),
            });
        }

        // Post-404 middleware: SPA routes -> index.html; /api/* -> JSON error.
        app.Use(async (context, next) =>
        {
            await next();
            if (context.Response.HasStarted) return;
            int status = context.Response.StatusCode;

            PathString path = context.Request.Path;
            if (path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
            {
                if (status != StatusCodes.Status404NotFound && status != StatusCodes.Status405MethodNotAllowed) return;
                bool methodNotAllowed = status == StatusCodes.Status405MethodNotAllowed;
                context.Response.ContentType = "application/json; charset=utf-8";
                context.Response.Headers.CacheControl = "no-store";
                var error = new ApiErrorDto
                {
                    Error = methodNotAllowed ? "method_not_allowed" : "not_found",
                    Message = methodNotAllowed ? "该接口不支持此请求方法" : "接口不存在",
                };
                await context.Response.WriteAsync(JsonSerializer.Serialize(error, JsonDefaults.Options), context.RequestAborted)
                    .ConfigureAwait(false);
                return;
            }

            if (status != StatusCodes.Status404NotFound) return;
            if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method)) return;
            if (Path.HasExtension(path.Value)) return; // a missing /src/foo.js must stay a 404

            await ServeIndexAsync(context, webRoot).ConfigureAwait(false);
        });
    }

    private static async Task ServeIndexAsync(HttpContext context, string webRoot)
    {
        string indexPath = Path.Combine(webRoot, "index.html");
        if (!File.Exists(indexPath))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            context.Response.ContentType = "text/html; charset=utf-8";
            await context.Response.WriteAsync(
                "<!doctype html><meta charset=\"utf-8\"><title>Stadia Hub</title>" +
                "<body style=\"font-family:system-ui;background:#05070c;color:#e6edf7;padding:40px\">" +
                "<h1>Stadia Hub 前端尚未就绪</h1><p>未找到 src/StadiaHub.Web/public/index.html。</p></body>",
                context.RequestAborted).ConfigureAwait(false);
            return;
        }

        byte[] bytes = await File.ReadAllBytesAsync(indexPath, context.RequestAborted).ConfigureAwait(false);
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
        context.Response.Headers.Pragma = "no-cache";
        context.Response.Headers.Expires = "0";
        context.Response.ContentLength = bytes.Length;
        if (!HttpMethods.IsHead(context.Request.Method))
        {
            await context.Response.Body.WriteAsync(bytes, context.RequestAborted).ConfigureAwait(false);
        }
    }

    private static void ApplyCacheHeaders(HttpContext context, string fileName)
    {
        string path = context.Request.Path.Value ?? "";
        if (fileName.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
            context.Response.Headers.Pragma = "no-cache";
            context.Response.Headers.Expires = "0";
        }
        else if (HashedAssetRegex.IsMatch(fileName))
        {
            context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        }
        else if (path.StartsWith("/vendor/", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.Headers.CacheControl = "public, max-age=86400";
        }
        else
        {
            // Un-hashed app modules must revalidate so edits appear on reload.
            context.Response.Headers.CacheControl = "no-cache";
        }
    }

    private static FileExtensionContentTypeProvider BuildContentTypeProvider()
    {
        var provider = new FileExtensionContentTypeProvider();
        provider.Mappings[".js"] = "text/javascript; charset=utf-8";
        provider.Mappings[".mjs"] = "text/javascript; charset=utf-8";
        provider.Mappings[".css"] = "text/css; charset=utf-8";
        provider.Mappings[".html"] = "text/html; charset=utf-8";
        provider.Mappings[".htm"] = "text/html; charset=utf-8";
        provider.Mappings[".json"] = "application/json; charset=utf-8";
        provider.Mappings[".map"] = "application/json; charset=utf-8";
        provider.Mappings[".webmanifest"] = "application/manifest+json";
        provider.Mappings[".svg"] = "image/svg+xml";
        provider.Mappings[".png"] = "image/png";
        provider.Mappings[".jpg"] = "image/jpeg";
        provider.Mappings[".jpeg"] = "image/jpeg";
        provider.Mappings[".webp"] = "image/webp";
        provider.Mappings[".avif"] = "image/avif";
        provider.Mappings[".gif"] = "image/gif";
        provider.Mappings[".ico"] = "image/x-icon";
        provider.Mappings[".bmp"] = "image/bmp";
        provider.Mappings[".woff"] = "font/woff";
        provider.Mappings[".woff2"] = "font/woff2";
        provider.Mappings[".ttf"] = "font/ttf";
        provider.Mappings[".otf"] = "font/otf";
        provider.Mappings[".wasm"] = "application/wasm";
        provider.Mappings[".glb"] = "model/gltf-binary";
        provider.Mappings[".gltf"] = "model/gltf+json";
        provider.Mappings[".bin"] = "application/octet-stream";
        provider.Mappings[".hdr"] = "image/vnd.radiance";
        provider.Mappings[".exr"] = "image/x-exr";
        provider.Mappings[".ktx2"] = "image/ktx2";
        provider.Mappings[".mp3"] = "audio/mpeg";
        provider.Mappings[".ogg"] = "audio/ogg";
        provider.Mappings[".wav"] = "audio/wav";
        provider.Mappings[".mp4"] = "video/mp4";
        provider.Mappings[".webm"] = "video/webm";
        provider.Mappings[".txt"] = "text/plain; charset=utf-8";
        provider.Mappings[".md"] = "text/markdown; charset=utf-8";
        provider.Mappings[".xml"] = "application/xml";
        provider.Mappings[".pdf"] = "application/pdf";
        provider.Mappings[".zip"] = "application/zip";
        return provider;
    }
}
