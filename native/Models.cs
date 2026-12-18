using System;
using System.Collections.Generic;
using System.Drawing;

namespace DshScreenshot
{
    public sealed class ImageLimits
    {
        public long MaxPixels = 4194304;
        public int MaxDimension = 8192;
        public long MaxBytes = 4194304;
        public int MaxImagesPerMessage = 20;
        public long MaxMessageImageBytes = 20L * 4194304L;

        public static ImageLimits Effective(ImageLimits runtime)
        {
            ImageLimits result = new ImageLimits();
            if (runtime == null) return result;
            result.MaxPixels = runtime.MaxPixels > 0 ? Math.Min(4194304L, runtime.MaxPixels) : 4194304L;
            result.MaxDimension = runtime.MaxDimension > 0 ? Math.Min(8192, runtime.MaxDimension) : 8192;
            result.MaxBytes = runtime.MaxBytes > 0 ? Math.Min(4194304L, runtime.MaxBytes) : 4194304L;
            result.MaxImagesPerMessage = runtime.MaxImagesPerMessage > 0 ? Math.Min(20, runtime.MaxImagesPerMessage) : 20;
            result.MaxMessageImageBytes = runtime.MaxMessageImageBytes > 0 ? Math.Min(20L * 4194304L, runtime.MaxMessageImageBytes) : 20L * 4194304L;
            return result;
        }

        public bool IsSafeSingle(int width, int height, long encodedBytes)
        {
            return width > 0 && height > 0
                && (long)width * (long)height <= MaxPixels
                && Math.Max(width, height) <= MaxDimension
                && encodedBytes <= MaxBytes;
        }
    }

    public static class CaptureModes
    {
        public const string Rectangle = "rectangle";
        public const string Fullscreen = "fullscreen";
        public const string Circle = "circle";
        public const string Long = "long";

        public static bool IsValid(string mode)
        {
            return mode == Rectangle || mode == Fullscreen || mode == Circle || mode == Long;
        }
    }

    public enum AnnotationKind
    {
        Rectangle,
        Ellipse,
        Arrow,
        Pen,
        Mosaic,
        Blur,
        Text,
        Number
    }

    public sealed class Annotation
    {
        public AnnotationKind Kind;
        public float X;
        public float Y;
        public float W;
        public float H;
        public float EndX;
        public float EndY;
        public List<PointF> Points;
        public Color Color = Color.Red;
        public int StrokeWidth = 3;
        public int FontSize = 24;
        public string Text = "";
        public int Number;
        public float Radius = 16f;

        public Annotation Clone()
        {
            Annotation copy = (Annotation)MemberwiseClone();
            if (Points != null) copy.Points = new List<PointF>(Points);
            return copy;
        }
    }

    public sealed class EditorSnapshot
    {
        public List<Annotation> Items = new List<Annotation>();
        public int NextNumber = 1;

        public EditorSnapshot Clone()
        {
            EditorSnapshot copy = new EditorSnapshot();
            copy.NextNumber = NextNumber;
            copy.Items = new List<Annotation>();
            for (int i = 0; i < Items.Count; i++) copy.Items.Add(Items[i].Clone());
            return copy;
        }
    }

    /// <summary>Snapshot-based annotation history covering draw, move, edit, delete, and clear.</summary>
    public sealed class SnapshotHistory
    {
        private readonly List<EditorSnapshot> undoStack = new List<EditorSnapshot>();
        private readonly List<EditorSnapshot> redoStack = new List<EditorSnapshot>();
        public EditorSnapshot Current = new EditorSnapshot();
        public bool CanUndo { get { return undoStack.Count > 0; } }
        public bool CanRedo { get { return redoStack.Count > 0; } }

        public void Commit(EditorSnapshot next)
        {
            undoStack.Add(Current.Clone());
            if (undoStack.Count > 120) undoStack.RemoveAt(0);
            redoStack.Clear();
            Current = next.Clone();
        }

        public bool Undo()
        {
            if (undoStack.Count == 0) return false;
            redoStack.Add(Current.Clone());
            Current = undoStack[undoStack.Count - 1];
            undoStack.RemoveAt(undoStack.Count - 1);
            return true;
        }

        public bool Redo()
        {
            if (redoStack.Count == 0) return false;
            undoStack.Add(Current.Clone());
            Current = redoStack[redoStack.Count - 1];
            redoStack.RemoveAt(redoStack.Count - 1);
            return true;
        }
    }

    public sealed class ArtifactInfo
    {
        public string Path;
        public int Width;
        public int Height;
        public long Bytes;
        public string Sha256;
    }

    public sealed class DeliveryResult
    {
        public string CaptureId;
        public string Mode;
        public int Width;
        public int Height;
        public long Bytes;
        public string Sha256;
        public string PngPath;
        public string Clipboard = "failed";
        public string ClipboardError;
        public bool Oversized;
        public string SavedPath;
        public List<ArtifactInfo> Slices = new List<ArtifactInfo>();
        public List<Dictionary<string, object>> Warnings = new List<Dictionary<string, object>>();
        public bool Deliverable = true;
        public string FailureCode;
        public string FailureMessage;
    }

    public sealed class CaptureFailure : Exception
    {
        public string Code;
        public CaptureFailure(string code, string message) : base(message) { Code = code; }
    }
}
