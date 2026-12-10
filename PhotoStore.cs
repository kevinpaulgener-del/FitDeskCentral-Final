// FitDesk Central - ID card photos (stored in MongoDB, collection "photos", one photo per member or trainer ID).
//
// Only the front desk window offers "Change photo" (the member and trainer windows only show the photo).
// A chosen picture is cropped to the shape of the photo frame on the ID card (4:5) and shrunk to 240 x 300 pixels
// as a JPEG, so each photo is only a few dozen kilobytes.

#nullable disable

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using MongoDB.Bson;
using MongoDB.Driver;

namespace FitDeskCentral
{
    internal static class PhotoStore
    {
        public const int PhotoWidth = 240, PhotoHeight = 300;      // 4:5, same shape as the frame on the card
        private const long MaxFileBytes = 15L * 1024 * 1024;

        private static readonly Dictionary<string, Image> Cache = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> NoPhoto = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static IMongoCollection<BsonDocument> Col
        {
            get { return Db.Database.GetCollection<BsonDocument>("photos"); }
        }

        /// <summary>The photo of this member or trainer, or null (the card then shows the silhouette).</summary>
        public static Image Get(string personId)
        {
            if (string.IsNullOrEmpty(personId)) { return null; }
            Image cached;
            if (Cache.TryGetValue(personId, out cached)) { return cached; }
            if (NoPhoto.Contains(personId) || !Pages.DataStore.Online) { return null; }

            try
            {
                BsonDocument d = Col.Find(Builders<BsonDocument>.Filter.Eq("_id", personId)).FirstOrDefault();
                if (d == null)
                {
                    NoPhoto.Add(personId);
                    return null;
                }
                Image img = FromBytes(d["data"].AsBsonBinaryData.Bytes);
                Cache[personId] = img;
                return img;
            }
            catch (Exception)
            {
                return null;   // show the silhouette if the photo cannot be read
            }
        }

        /// <summary>Crops, shrinks and saves a new photo for this ID.</summary>
        public static bool Set(string personId, Image source, out string error)
        {
            error = null;
            try
            {
                byte[] jpeg = Encode(source);
                var doc = new BsonDocument
                {
                    { "_id", personId },
                    { "contentType", "image/jpeg" },
                    { "data", new BsonBinaryData(jpeg) },
                    { "updatedAt", new BsonDateTime(DateTime.UtcNow) },
                    { "updatedBy", "Front desk" }
                };
                Col.ReplaceOne(Builders<BsonDocument>.Filter.Eq("_id", personId), doc, new ReplaceOptions { IsUpsert = true });
                Cache[personId] = FromBytes(jpeg);
                NoPhoto.Remove(personId);
                return true;
            }
            catch (Exception ex)
            {
                error = "The photo could not be saved: " + ex.Message;
                return false;
            }
        }

        /// <summary>Deletes the photo (the card goes back to the silhouette).</summary>
        public static void Remove(string personId)
        {
            Cache.Remove(personId);
            NoPhoto.Add(personId);
            if (!Pages.DataStore.Online) { return; }
            try { Col.DeleteOne(Builders<BsonDocument>.Filter.Eq("_id", personId)); }
            catch (Exception ex) { Pages.DataStore.Warn(ex); }
        }

        /// <summary>Opens a picture file safely. Returns null and an error message if it is not a usable picture.</summary>
        public static Image LoadFile(string path, out string error)
        {
            error = null;
            try
            {
                if (new FileInfo(path).Length > MaxFileBytes)
                {
                    error = "That picture is too big (the maximum is 15 MB).";
                    return null;
                }
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (Image img = Image.FromStream(stream))
                {
                    ApplyOrientation(img);          // phone photos can be stored sideways
                    return new Bitmap(img);         // a copy that no longer depends on the file
                }
            }
            catch (Exception)
            {
                error = "That file could not be opened as a picture. Choose a JPG, PNG or BMP file.";
                return null;
            }
        }

        // ------------------------------------------------------------ helpers

        private static Image FromBytes(byte[] bytes)
        {
            using (var ms = new MemoryStream(bytes))
            using (Image img = Image.FromStream(ms))
            {
                return new Bitmap(img);
            }
        }

        private static byte[] Encode(Image source)
        {
            float target = PhotoWidth / (float)PhotoHeight;
            float ratio = source.Width / (float)source.Height;
            RectangleF crop;
            if (ratio > target)
            {
                float w = source.Height * target;                      // too wide: cut the sides
                crop = new RectangleF((source.Width - w) / 2f, 0, w, source.Height);
            }
            else
            {
                float h = source.Width / target;                       // too tall: cut mostly from the bottom (keeps the face)
                crop = new RectangleF(0, (source.Height - h) * 0.25f, source.Width, h);
            }

            using (var bmp = new Bitmap(PhotoWidth, PhotoHeight))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.White);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(source, new Rectangle(0, 0, PhotoWidth, PhotoHeight), crop.X, crop.Y, crop.Width, crop.Height, GraphicsUnit.Pixel);
                }

                ImageCodecInfo jpeg = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                using (var parameters = new EncoderParameters(1))
                using (var ms = new MemoryStream())
                {
                    parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 85L);
                    bmp.Save(ms, jpeg, parameters);
                    return ms.ToArray();
                }
            }
        }

        private static void ApplyOrientation(Image img)
        {
            const int OrientationTag = 0x0112;
            if (Array.IndexOf(img.PropertyIdList, OrientationTag) < 0) { return; }
            int orientation = img.GetPropertyItem(OrientationTag).Value[0];
            if (orientation == 3) { img.RotateFlip(RotateFlipType.Rotate180FlipNone); }
            else if (orientation == 6) { img.RotateFlip(RotateFlipType.Rotate90FlipNone); }
            else if (orientation == 8) { img.RotateFlip(RotateFlipType.Rotate270FlipNone); }
        }
    }
}
