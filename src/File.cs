using ImageMagick;
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
#if netcore
using Microsoft.AspNetCore.Http;
#else
using System.Web;
#endif

namespace FroalaEditor
{
    /// <summary>
    /// File functionality.
    /// </summary>
    public static class File
    {
        /// <summary>
        /// Content type string used in http multipart.
        /// </summary>
        public static string MultipartContentType = "multipart/form-data";

        /// <summary>
        /// File default options.
        /// </summary>
        public static FileOptions defaultOptions = new FileOptions();

        /// <summary>
        /// Check http request content type.
        /// </summary>
        /// <returns>true if content type is multipart.</returns>
        public static bool CheckContentType(HttpContext httpContext)
        {       
            bool isMultipart = httpContext.Request.ContentType.StartsWith(MultipartContentType);

            return isMultipart;
        }

        /// <summary>
        /// Uploads a file to disk.
        /// </summary>
        /// <param name="httpContext">The HttpContext object containing information about the request.</param>
        /// <param name="fileRoute">Server route where the file will be uploaded. This route must be public to be accesed by the editor.</param>
        /// <param name="options">File options.</param>
        /// <returns>Object with link.</returns>
        public static object Upload(HttpContext httpContext, string fileRoute, FileOptions options = null)
        {
            // Use default file options.
            if (options == null)
            {
                options = defaultOptions;
            }

            if (!CheckContentType(httpContext))
            {
                throw new Exception("Invalid contentType. It must be " + MultipartContentType);
            }

            var httpRequest = httpContext.Request;

            int filesCount = 0;
#if netcore
            filesCount = httpRequest.Form.Files.Count;
#else
            filesCount = httpRequest.Files.Count;
#endif

            if (filesCount == 0)
            {
                throw new Exception("No file found");
            }

            // Get HTTP posted file based on the fieldname. 
#if netcore
            var file = httpRequest.Form.Files.GetFile(options.Fieldname);
#else
            var file = httpRequest.Files.Get(options.Fieldname);
#endif

            if (file == null)
            {
                throw new Exception("Fieldname is not correct. It must be: " + options.Fieldname);
            }

            // Generate Random name.
            string extension = Utils.GetFileExtension(file.FileName);

            string name = $"{Utils.GenerateUniqueString()}.{extension}";

            string link = fileRoute + name; 

            // Bug Fixes in File.cs #2
            // https://github.com/froala/wysiwyg-editor-dotnet-sdk/issues/2
            // Create directory if it doesn't exist.
            var fileRoutePath = new FileInfo(File.GetAbsoluteServerPath(fileRoute));
            if (fileRoutePath.Directory != null && !fileRoutePath.Directory.Exists)
            {
                fileRoutePath.Directory.Create();
            }

            // Copy contents to memory stream.
            Stream stream;
#if netcore
            stream = new MemoryStream();
            file.CopyTo(stream);
            stream.Position = 0;
#else
            stream = file.InputStream;
#endif

            String serverPath = File.GetAbsoluteServerPath(link);

            // Save file to disk.
            Save(stream, serverPath, options);

            // Check if the file is valid.
            if (options.Validation != null && !options.Validation.Check(serverPath, file.ContentType))
            {
                // Remove the saved file by the path it was written to. Delete()
                // takes a link relative to wwwroot, which "link" isn't on
                // ASP.NET Core, so the file used to stay on disk.
                if (System.IO.File.Exists(serverPath))
                {
                    System.IO.File.Delete(serverPath);
                }
                throw new Exception("File does not meet the validation.");
            }

            // Make sure it is compatible with ASP.NET Core.
            return new { link = link.Replace("wwwroot/", "") };
        }

        /// <summary>
        /// Get absolute server path.
        /// </summary>
        /// <param name="path">Relative path.</param>
        /// <returns>Absolute path.</returns>
        public static String GetAbsoluteServerPath(string path) 
        {
#if netcore
            return path;
#else 
            return HttpContext.Current.Server.MapPath(path);
#endif
        }

        /// <summary>
        /// Save an input file stream to disk.
        /// </summary>
        /// <param name="fileStream">Input file stream</param>
        /// <param name="link">Server file path.</param>
        /// <param name="options">File options.</param>
        public static void Save(Stream fileStream, string filePath, FileOptions options)
        {
            if (options is ImageOptions && ((ImageOptions)options).ResizeGeometry != null)
            {
                // Resize file and save it. A file saved as .gif is read as a
                // collection and resized frame by frame, so it stays animated.
                // Any other extension gets the first frame only: formats like
                // PNG and JPEG hold one frame, and writing several would split
                // them into name-0.png, name-1.png and leave the link empty.
                if (string.Equals(Path.GetExtension(filePath), ".gif", StringComparison.OrdinalIgnoreCase))
                {
                    using (MagickImageCollection images = new MagickImageCollection(fileStream))
                    {
                        if (images.Count > 1)
                        {
                            images.Coalesce();
                        }
                        foreach (IMagickImage<ushort> image in images)
                        {
                            image.Resize(((ImageOptions)options).ResizeGeometry);
                        }
                        images.Write(filePath);
                    }
                }
                else
                {
                    using (MagickImage image = new MagickImage(fileStream))
                    {
                        image.Resize(((ImageOptions)options).ResizeGeometry);
                        image.Write(filePath);
                    }
                }
            }
            else
            {
                // Save file to disk.
                Console.WriteLine(filePath);
                FileStream writerfileStream = System.IO.File.Create(filePath);
                fileStream.CopyTo(writerfileStream);
                writerfileStream.Dispose();
            }
        }

        // How Upload names files: 40 hex characters and the extension.
        private static readonly Regex UploadName = new Regex("^[0-9a-f]{40}\\.[^./]*$");

        /// <summary>
        /// Delete a file from disk, only if it is named the way uploads are.
        /// Prefer Delete(filePath, folder), which also checks the folder.
        /// </summary>
        /// <param name="filePath">The link Upload returned, such as "uploads/name.png".</param>
        public static void Delete(string filePath)
        {
            string relative = SafeRelativePath(filePath);
            if (relative == null || !UploadName.IsMatch(relative.Substring(relative.LastIndexOf('/') + 1)))
            {
                return;
            }
            DeleteRelative(relative);
        }

        /// <summary>
        /// Delete a file from disk, only if it is in the given upload folder.
        /// Anything else, including paths with "." or ".." segments, is left alone.
        /// </summary>
        /// <param name="filePath">The link Upload returned, such as "uploads/name.png".</param>
        /// <param name="folder">The folder passed to Upload, such as "wwwroot/uploads/" or "/Public/".</param>
        public static void Delete(string filePath, string folder)
        {
            string relative = SafeRelativePath(filePath);
            string prefix = SafeRelativePath(folder);
            if (relative == null || prefix == null)
            {
                return;
            }
#if netcore
            // Links are relative to wwwroot, which the upload folder includes.
            if (prefix.StartsWith("wwwroot/", StringComparison.Ordinal))
            {
                prefix = prefix.Substring("wwwroot/".Length);
            }
#endif
            if (!prefix.EndsWith("/", StringComparison.Ordinal))
            {
                prefix += "/";
            }
            if (!relative.StartsWith(prefix, StringComparison.Ordinal))
            {
                return;
            }
            DeleteRelative(relative);
        }

        // The path without leading slashes, or null if it could point anywhere
        // but where it says: backslashes, a drive or scheme, or "." and ".." segments.
        private static string SafeRelativePath(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Contains("\\") || path.Contains(":"))
            {
                return null;
            }
            string relative = path.TrimStart('/');
            string[] segments = relative.TrimEnd('/').Split('/');
            if (relative.Length == 0 || segments.Any(segment => segment.Length == 0 || segment == "." || segment == ".."))
            {
                return null;
            }
            return relative;
        }

        private static void DeleteRelative(string relative)
        {
#if netcore
            string filePath = "wwwroot/" + relative;
#else
            // Map it the way Upload does, from the site root, so an app under
            // a sub-path (/myapp/Public/...) finds the file it saved.
            string filePath = File.GetAbsoluteServerPath("/" + relative);
#endif
            if (System.IO.File.Exists(filePath))
            {
                System.IO.File.Delete(filePath);
            }
        }
    }
}
