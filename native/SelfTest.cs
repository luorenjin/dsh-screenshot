using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DshScreenshot
{
    public static class SelfTest
    {
        private static Bitmap MakePattern(int width, int height, int seed)
        {
            Bitmap bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            Rectangle rect = new Rectangle(0, 0, width, height);
            BitmapData data = bmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] bytes = new byte[data.Stride * height];
                Random rng = new Random(seed);
                for (int y = 0; y < height; y++)
                {
                    int row = y * data.Stride;
                    for (int x = 0; x < width; x++)
                    {
                        int i = row + x * 4;
                        bytes[i] = (byte)rng.Next(0, 256);
                        bytes[i + 1] = (byte)rng.Next(0, 256);
                        bytes[i + 2] = (byte)rng.Next(0, 256);
                        bytes[i + 3] = 255;
                    }
                }
                Marshal.Copy(bytes, 0, data.Scan0, bytes.Length);
            }
            finally { bmp.UnlockBits(data); }
            return bmp;
        }

        private static Bitmap Crop(Bitmap source, int x, int y, int w, int h)
        {
            Bitmap crop = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(crop))
            {
                g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                g.DrawImage(source, new Rectangle(0, 0, w, h), new Rectangle(x, y, w, h), GraphicsUnit.Pixel);
            }
            return crop;
        }

        private static Bitmap DecodePng(byte[] bytes)
        {
            using (MemoryStream stream = new MemoryStream(bytes))
            using (Bitmap image = new Bitmap(stream))
            {
                return new Bitmap(image);
            }
        }

        private static void AddCheck(Dictionary<string, object> report, string name, bool ok, string detail)
        {
            Dictionary<string, object> check = new Dictionary<string, object>();
            check["name"] = name; check["ok"] = ok;
            if (detail != null) check["detail"] = detail;
            ((List<Dictionary<string, object>>)report["checks"]).Add(check);
            if (!ok) report["ok"] = false;
        }

        private static void RunCheck(Dictionary<string, object> report, string name, Action<Dictionary<string, object>> body)
        {
            try { body(report); }
            catch (Exception ex)
            {
                string detail = ex.GetType().Name + ": " + ex.Message;
                if (ex.StackTrace != null)
                {
                    string[] frames = ex.StackTrace.Split('\n');
                    for (int i = 0; i < Math.Min(5, frames.Length); i++) detail += " @ " + frames[i].Trim();
                }
                AddCheck(report, name, false, detail);
            }
        }

    public static int Run()
        {
            Dictionary<string, object> report = new Dictionary<string, object>();
            report["ok"] = true;
            report["helperVersion"] = "0.1.0";
            report["checks"] = new List<Dictionary<string, object>>();

            RunCheck(report, "hotkey_parser", delegate(Dictionary<string, object> r)
            {
                string code, message;
                HotkeySpec a = HotkeyParser.Parse("Alt+A", out code, out message);
                bool ok = a != null && a.Canonical == "Alt+A" && a.VirtualKey == (uint)'A' && a.Alt && !a.Ctrl;
                HotkeySpec b = HotkeyParser.Parse("Shift+Ctrl+F12", out code, out message);
                ok = ok && b != null && b.Canonical == "Ctrl+Shift+F12" && b.VirtualKey == 0x7B;
                ok = ok && HotkeyParser.Parse("Win+A", out code, out message) == null && code == "HOTKEY_INVALID";
                ok = ok && HotkeyParser.Parse("A", out code, out message) == null;
                ok = ok && HotkeyParser.Parse("Ctrl+Alt", out code, out message) == null;
                ok = ok && HotkeyParser.Parse("Alt+F4", out code, out message) == null;
                AddCheck(r, "valid_and_invalid_combinations", ok, null);
            });

            RunCheck(report, "circle_alpha_and_png", delegate(Dictionary<string, object> r)
            {
                using (Bitmap baseBmp = MakePattern(200, 200, 3))
                using (Bitmap masked = ImageOperations.ApplyCircleMask(baseBmp))
                {
                    bool corners = masked.GetPixel(0, 0).A == 0 && masked.GetPixel(199, 0).A == 0 && masked.GetPixel(0, 199).A == 0 && masked.GetPixel(199, 199).A == 0;
                    bool center = masked.GetPixel(100, 100).A == 255;
                    int edgeAlpha = masked.GetPixel(0, 100).A;
                    AddCheck(r, "circle_corners_transparent_center_opaque", corners && center, "edge alpha=" + edgeAlpha);
                    AddCheck(r, "circle_edge_antialiased", edgeAlpha > 0 && edgeAlpha < 255, "alpha=" + edgeAlpha);

                    List<Annotation> items = new List<Annotation>();
                    Annotation rect = new Annotation();
                    rect.Kind = AnnotationKind.Rectangle; rect.X = 2; rect.Y = 2; rect.W = 196; rect.H = 196; rect.Color = Color.FromArgb(255, 0, 0); rect.StrokeWidth = 8;
                    items.Add(rect);
                    Annotation number = new Annotation();
                    number.Kind = AnnotationKind.Number; number.X = 100; number.Y = 100; number.Number = 1; number.Radius = 20; number.Color = Color.FromArgb(10, 132, 255); number.StrokeWidth = 3;
                    items.Add(number);
                    Annotation mosaic = new Annotation();
                    mosaic.Kind = AnnotationKind.Mosaic; mosaic.X = 40; mosaic.Y = 40; mosaic.W = 50; mosaic.H = 50; mosaic.StrokeWidth = 2;
                    items.Add(mosaic);
                    string code, message;
                    using (Bitmap flat = ImageOperations.Flatten(masked, items, true, out code, out message))
                    {
                        bool alphaKept = flat.GetPixel(0, 0).A == 0 && flat.GetPixel(199, 199).A == 0 && flat.GetPixel(0, 100).A == masked.GetPixel(0, 100).A;
                        bool insideDrawn = flat.GetPixel(100, 100) != masked.GetPixel(100, 100);
                        AddCheck(r, "circle_annotations_clipped_alpha_kept", alphaKept && insideDrawn, null);
                        string encError;
                        byte[] png = ImageOperations.EncodePng(flat, true, out encError);
                        AddCheck(r, "png_encode_alpha", png != null && encError == null, encError);
                        if (png != null)
                        {
                            using (Bitmap decoded = DecodePng(png))
                            {
                                bool ok = decoded.Width == 200 && decoded.Height == 200 && decoded.GetPixel(0, 0).A == 0 && decoded.GetPixel(199, 199).A == 0 && decoded.GetPixel(100, 100).A == 255;
                                AddCheck(r, "png_decode_roundtrip_circle", ok, null);
                            }
                        }
                    }
                }
            });

            RunCheck(report, "annotations_flatten_undo_redo", delegate(Dictionary<string, object> r)
            {
                using (Bitmap baseBmp = MakePattern(420, 320, 13))
                {
                    List<Annotation> items = new List<Annotation>();
                    Annotation a1 = new Annotation(); a1.Kind = AnnotationKind.Rectangle; a1.X = 20; a1.Y = 20; a1.W = 80; a1.H = 50; a1.Color = Color.Red; a1.StrokeWidth = 4; items.Add(a1);
                    Annotation a2 = new Annotation(); a2.Kind = AnnotationKind.Ellipse; a2.X = 120; a2.Y = 20; a2.W = 80; a2.H = 50; a2.Color = Color.Green; a2.StrokeWidth = 4; items.Add(a2);
                    Annotation a3 = new Annotation(); a3.Kind = AnnotationKind.Arrow; a3.X = 20; a3.Y = 90; a3.EndX = 100; a3.EndY = 120; a3.Color = Color.Blue; a3.StrokeWidth = 4; items.Add(a3);
                    Annotation a4 = new Annotation(); a4.Kind = AnnotationKind.Pen; a4.Points = new List<PointF>(new PointF[] { new PointF(130, 90), new PointF(160, 110), new PointF(190, 90) }); a4.Color = Color.Purple; a4.StrokeWidth = 4; items.Add(a4);
                    Annotation a5 = new Annotation(); a5.Kind = AnnotationKind.Mosaic; a5.X = 20; a5.Y = 150; a5.W = 80; a5.H = 60; a5.StrokeWidth = 2; items.Add(a5);
                    Annotation a6 = new Annotation(); a6.Kind = AnnotationKind.Blur; a6.X = 120; a6.Y = 150; a6.W = 80; a6.H = 60; a6.StrokeWidth = 4; items.Add(a6);
                    Annotation a7 = new Annotation(); a7.Kind = AnnotationKind.Text; a7.X = 240; a7.Y = 20; a7.Text = "Hello 世界\nLine2"; a7.FontSize = 24; a7.Color = Color.FromArgb(20, 20, 20); a7.StrokeWidth = 4; SizeF m = ImageOperations.MeasureText(a7.Text, a7.FontSize); a7.W = m.Width; a7.H = m.Height; items.Add(a7);
                    Annotation a8 = new Annotation(); a8.Kind = AnnotationKind.Number; a8.X = 280; a8.Y = 190; a8.Number = 1; a8.Radius = 18; a8.Color = Color.FromArgb(10, 132, 255); a8.StrokeWidth = 3; items.Add(a8);
                    string code, message;
                    using (Bitmap flat = ImageOperations.Flatten(baseBmp, items, false, out code, out message))
                    {
                        bool ok = flat != null && flat.Width == 420 && flat.Height == 320;
                        AddCheck(r, "flatten_all_tools_dimensions", ok, code == null ? null : code + ": " + message);
                        if (flat != null)
                        {
                            Color m1 = flat.GetPixel(24, 154), m2 = flat.GetPixel(27, 157);
                            bool mosaic = m1.ToArgb() == m2.ToArgb() && m1.ToArgb() != baseBmp.GetPixel(24, 154).ToArgb();
                            AddCheck(r, "mosaic_block_applied", mosaic, null);
                            bool blurChanged = false;
                            for (int x = 120; x < 200 && !blurChanged; x++) if (flat.GetPixel(x, 180).ToArgb() != baseBmp.GetPixel(x, 180).ToArgb()) blurChanged = true;
                            AddCheck(r, "blur_region_changed", blurChanged, null);
                            int dark = 0;
                            RectangleF tb = ImageOperations.AnnotationBounds(a7);
                            for (int y = (int)tb.Top; y < Math.Min(320, (int)tb.Bottom); y++)
                                for (int x = (int)tb.Left; x < Math.Min(420, (int)tb.Right); x++)
                                {
                                    Color p = flat.GetPixel(x, y);
                                    if (p.R < 90 && p.G < 90 && p.B < 90) dark++;
                                }
                            AddCheck(r, "text_chinese_multiline_rendered", dark > 30, "dark pixels=" + dark);
                            bool numberDrawn = false;
                            for (int y = 170; y < 212 && !numberDrawn; y++)
                                for (int x = 260; x < 300; x++)
                                {
                                    Color p = flat.GetPixel(x, y);
                                    if (p.B > p.R + 80) { numberDrawn = true; break; }
                                }
                            AddCheck(r, "number_marker_rendered", numberDrawn, null);
                            bool redDrawn = false;
                            for (int x = 20; x < 101; x++) { Color p = flat.GetPixel(x, 20); if (p.R > 180 && p.G < 90) { redDrawn = true; break; } }
                            AddCheck(r, "rectangle_rendered", redDrawn, null);
                            string encErr;
                            byte[] png = ImageOperations.EncodePng(flat, false, out encErr);
                            if (png != null)
                            {
                                using (Bitmap decoded = DecodePng(png))
                                {
                                    bool straight = decoded.Width == 420 && decoded.Height == 320 && decoded.GetPixel(0, 0).A == 255;
                                    AddCheck(r, "png_opaque_roundtrip", straight, null);
                                }
                            }
                            else AddCheck(r, "png_opaque_roundtrip", false, encErr);
                        }
                    }
                }
                SnapshotHistory history = new SnapshotHistory();
                EditorSnapshot one = new EditorSnapshot();
                Annotation shape = new Annotation(); shape.Kind = AnnotationKind.Rectangle; shape.X = 1; shape.Y = 1; shape.W = 10; shape.H = 10; one.Items.Add(shape);
                history.Commit(one);
                EditorSnapshot two = history.Current.Clone();
                Annotation mark = new Annotation(); mark.Kind = AnnotationKind.Number; mark.X = 20; mark.Y = 20; mark.Number = 1; two.Items.Add(mark); two.NextNumber = 2;
                history.Commit(two);
                bool undoOk = history.CanUndo && history.Undo() && history.Current.Items.Count == 1 && history.Current.NextNumber == 1;
                bool redoOk = history.Redo() && history.Current.Items.Count == 2 && history.Current.NextNumber == 2;
                history.Undo();
                EditorSnapshot cleared = new EditorSnapshot(); cleared.NextNumber = 1; history.Commit(cleared);
                bool clearUndo = history.Current.Items.Count == 0 && !history.CanRedo && history.Undo() && history.Current.Items.Count == 1;
                AddCheck(r, "undo_redo_clear_snapshot_history", undoOk && redoOk && clearUndo, null);
            });

            RunCheck(report, "slicing_and_save_paths", delegate(Dictionary<string, object> r)
            {
                string dir = Path.Combine(Path.GetTempPath(), "dsh-screenshot-selftest-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                try
                {
                    using (Bitmap full = MakePattern(320, 1800, 7))
                    {
                        ImageLimits budget = new ImageLimits();
                        budget.MaxPixels = 1000000; budget.MaxDimension = 4096; budget.MaxBytes = 600000; budget.MaxImagesPerMessage = 20; budget.MaxMessageImageBytes = 10 * 1024 * 1024;
                        List<ArtifactInfo> slices; string code, message;
                        bool ok = ImageOperations.TryCreateSlices(full, dir, budget, out slices, out code, out message);
                        AddCheck(r, "slice_plan_generated", ok && slices.Count > 0 && slices.Count <= budget.MaxImagesPerMessage, code == null ? "slices=" + slices.Count : code + ": " + message);
                        if (ok)
                        {
                            bool budgets = true, filesOk = true, overlaps = true;
                            string lastHash = Hashing.Sha256File(slices[0].Path);
                            for (int i = 0; i < slices.Count; i++)
                            {
                                ArtifactInfo info = slices[i];
                                if (info.Bytes > budget.MaxBytes || info.Width > budget.MaxDimension || (long)info.Width * info.Height > budget.MaxPixels) budgets = false;
                                if (!File.Exists(info.Path) || new FileInfo(info.Path).Length != info.Bytes || Hashing.Sha256File(info.Path) != info.Sha256) filesOk = false;
                                using (Bitmap slice = new Bitmap(info.Path))
                                {
                                    if (slice.Width != 320 || slice.Height != slices[0].Height) filesOk = false;
                                    if (i == 0)
                                    {
                                        bool sameTop = slice.GetPixel(0, 0).ToArgb() == full.GetPixel(0, 0).ToArgb();
                                        if (!sameTop) filesOk = false;
                                    }
                                    if (i == slices.Count - 1)
                                    {
                                        bool sameBottom = slice.GetPixel(17, slice.Height - 1).ToArgb() == full.GetPixel(17, full.Height - 1).ToArgb();
                                        if (!sameBottom) filesOk = false;
                                    }
                                }
                            }
                            if (slices.Count > 1)
                            {
                                int h = slices[0].Height;
                                int overlap = Math.Min(64, Math.Max(1, h / 4));
                                int step = h - overlap;
                                using (Bitmap next = new Bitmap(slices[1].Path))
                                {
                                    int mappedRow = (h - 1) - step;
                                    if (mappedRow < 0 || mappedRow >= next.Height) overlaps = false;
                                    else overlaps = next.GetPixel(9, mappedRow).ToArgb() == full.GetPixel(9, h - 1).ToArgb();
                                }
                            }
                            AddCheck(r, "slice_budgets_files_and_hashes", budgets && filesOk, null);
                            AddCheck(r, "slices_top_to_bottom_with_overlap", overlaps, null);
                        }
                        ImageLimits tooFew = new ImageLimits(); tooFew.MaxPixels = 100000; tooFew.MaxDimension = 4096; tooFew.MaxBytes = 120000; tooFew.MaxImagesPerMessage = 2;
                        List<ArtifactInfo> ignored;
                        ImageOperations.TryCreateSlices(full, dir, tooFew, out ignored, out code, out message);
                        AddCheck(r, "too_many_tiles_rejected", code == "TOO_MANY_TILES", code);
                        ImageLimits narrow = new ImageLimits(); narrow.MaxDimension = 100;
                        ImageOperations.TryCreateSlices(full, dir, narrow, out ignored, out code, out message);
                        AddCheck(r, "unsplitable_width_rejected", code == "UNSPLITABLE_WIDTH", code);
                    }
                    string saveErr;
                    DateTime stamp = new DateTime(2026, 12, 17, 12, 34, 56);
                    string first = ImageOperations.UniqueScreenshotPath(dir, stamp, out saveErr);
                    bool firstOk = first != null && Path.GetFileName(first) == "DSH Screenshot 2026-12-17 12-34-56.png";
                    File.WriteAllBytes(first, new byte[] { 1, 2, 3 });
                    string second = ImageOperations.UniqueScreenshotPath(dir, stamp, out saveErr);
                    bool secondOk = second != null && Path.GetFileName(second) == "DSH Screenshot 2026-12-17 12-34-56 (2).png";
                    AddCheck(r, "unique_screenshot_filename_suffix", firstOk && secondOk, second);
                }
                finally
                {
                    try { Directory.Delete(dir, true); } catch { }
                }
            });

            RunCheck(report, "long_stitching_synthetic", delegate(Dictionary<string, object> r)
            {
                using (Bitmap source = MakePattern(260, 1200, 11))
                {
                    int fh = 220;
                    using (Bitmap f0 = Crop(source, 0, 0, 260, fh))
                    using (Bitmap f1 = Crop(source, 0, 90, 260, fh))
                    {
                        int shift = FrameMatcher.EstimateShift(f0, f1);
                        AddCheck(r, "matcher_constant_shift_90", shift == 90, "estimated=" + shift);
                    }
                    ImageLimits limits = new ImageLimits();
                    using (Bitmap initial = Crop(source, 0, 0, 260, fh))
                    using (Bitmap next1 = Crop(source, 0, 90, 260, fh))
                    using (Bitmap next2 = Crop(source, 0, 230, 260, fh))
                    using (Bitmap dup = Crop(source, 0, 230, 260, fh))
                    using (LongCaptureAccumulator acc = new LongCaptureAccumulator(initial, limits))
                    {
                        int s1 = acc.AddFrame(next1);
                        int s2 = acc.AddFrame(next2);
                        int s3 = acc.AddFrame(dup);
                        bool shiftsOk = s1 == 90 && s2 == 140 && s3 == 0 && acc.FramesAdded == 2 && acc.TotalHeight == fh + 90 + 140;
                        AddCheck(r, "matcher_nonconstant_and_tail_repeat", shiftsOk, "shifts=" + s1 + "," + s2 + "," + s3);
                        using (Bitmap composed = acc.Compose())
                        {
                            bool contentOk = composed.Width == 260 && composed.Height == fh + 230;
                            for (int y = 0; y < composed.Height && contentOk; y += 7)
                            {
                                Color c = composed.GetPixel(33, y), expected = source.GetPixel(33, y);
                                if (c.ToArgb() != expected.ToArgb()) contentOk = false;
                            }
                            AddCheck(r, "matcher_composed_content_continuous", contentOk, null);
                        }
                        using (Bitmap preview = acc.BuildPreview(130, 160))
                        {
                            bool previewOk = preview != null && preview.Width > 0 && preview.Height > 0 && preview.Width <= 130 && preview.Height <= 160
                                && acc.ViewportTop == acc.TotalHeight - acc.FrameHeight && acc.FrameHeight == fh;
                            AddCheck(r, "auto_preview_builder_bounded_and_viewport_tracked", previewOk,
                                preview == null ? "null" : preview.Width + "x" + preview.Height);
                        }
                    }
                    using (Bitmap initial = Crop(source, 0, 0, 260, fh))
                    using (Bitmap fixedHeaderFrame = Crop(source, 0, 120, 260, fh))
                    {
                        Color headerColor = Color.FromArgb(255, 24, 26, 30);
                        for (int y = 0; y < 20; y++) for (int x = 0; x < 260; x++) { initial.SetPixel(x, y, headerColor); fixedHeaderFrame.SetPixel(x, y, headerColor); }
                        using (LongCaptureAccumulator acc = new LongCaptureAccumulator(initial, limits))
                        {
                            int s = acc.AddFrame(fixedHeaderFrame);
                            AddCheck(r, "matcher_fixed_header_simulated", s == 120 && acc.TotalHeight == fh + 120, "estimated=" + s);
                        }
                    }
                    using (Bitmap initial = Crop(source, 0, 0, 260, fh))
                    using (Bitmap same = Crop(source, 0, 0, 260, fh))
                    using (LongCaptureAccumulator acc = new LongCaptureAccumulator(initial, limits))
                    {
                        int s = acc.AddFrame(same);
                        AddCheck(r, "matcher_no_scroll_detected", s == 0 && acc.FramesAdded == 0, "estimated=" + s);
                    }
                }
            });

            RunCheck(report, "manual_long_stitching_bidirectional", delegate(Dictionary<string, object> r)
            {
                using (Bitmap source = MakePattern(260, 1400, 17))
                {
                    int fh = 220;
                    ImageLimits limits = new ImageLimits();
                    using (Bitmap initial = Crop(source, 0, 300, 260, fh))
                    using (ManualLongAccumulator acc = new ManualLongAccumulator(initial, limits))
                    {
                        int[] tops = new int[] { 210, 120, 210, 300, 390, 480 };
                        int[] added = new int[tops.Length];
                        int[] dirs = new int[tops.Length];
                        for (int i = 0; i < tops.Length; i++)
                        {
                            using (Bitmap frame = Crop(source, 0, tops[i], 260, fh))
                            {
                                int dir;
                                added[i] = acc.AddFrame(frame, out dir);
                                dirs[i] = dir;
                            }
                        }
                        int a1 = added[0], a2 = added[1], a3 = added[2], a4 = added[3], a5 = added[4], a6 = added[5];
                        bool directionsOk = dirs[0] == -1 && dirs[1] == -1 && dirs[2] == 1 && dirs[3] == 1 && dirs[4] == 1 && dirs[5] == 1;
                        bool metrics = a1 == 90 && a2 == 90 && a3 == 0 && a4 == 0 && a5 == 90 && a6 == 90
                            && directionsOk && acc.TotalHeight == 580 && acc.FramesAdded == 4 && acc.ViewTop == 180;
                        AddCheck(r, "manual_matcher_tracks_up_and_down_without_duplicates", metrics,
                            "added=" + a1 + "," + a2 + "," + a3 + "," + a4 + "," + a5 + "," + a6 + " dirs=" + String.Join(",", dirs) + " total=" + acc.TotalHeight + " frames=" + acc.FramesAdded + " viewTop=" + acc.ViewTop);
                        using (Bitmap composed = acc.Compose())
                        {
                            bool contentOk = composed.Width == 260 && composed.Height == 580;
                            for (int y = 0; y < composed.Height && contentOk; y += 5)
                            {
                                Color c = composed.GetPixel(37, y), expected = source.GetPixel(37, 120 + y);
                                if (c.ToArgb() != expected.ToArgb()) contentOk = false;
                            }
                            AddCheck(r, "manual_matcher_composed_has_contiguous_top_and_bottom", contentOk, "composed=" + composed.Width + "x" + composed.Height);
                        }
                        using (Bitmap preview = acc.BuildPreview(130, 200))
                        {
                            bool previewOk = preview != null && preview.Width > 0 && preview.Height > 0 && preview.Width <= 130 && preview.Height <= 200
                                && acc.ViewportTop == 360 && acc.FrameHeight == fh && acc.TotalHeight == 580;
                            AddCheck(r, "manual_preview_builder_bounded_and_viewport_tracked", previewOk,
                                preview == null ? "null" : preview.Width + "x" + preview.Height + " viewportTop=" + acc.ViewportTop);
                        }
                        using (Bitmap jumpBack = Crop(source, 0, 120, 260, fh))
                        {
                            int before = acc.TotalHeight, jumpDir;
                            int jumpAdded = acc.AddFrame(jumpBack, 0, out jumpDir);
                            bool historyHit = jumpAdded == 0 && jumpDir == 0 && !acc.LastFrameAmbiguous && acc.LastViewportChanged
                                && acc.ViewTop == -180 && acc.TotalHeight == before && acc.ViewportTop == 0;
                            AddCheck(r, "manual_history_locator_recognizes_already_captured_jump", historyHit,
                                "added=" + jumpAdded + " dir=" + jumpDir + " viewTop=" + acc.ViewTop + " viewportTop=" + acc.ViewportTop + " total=" + acc.TotalHeight);
                        }
                    }
                    using (Bitmap initial = Crop(source, 0, 300, 260, fh))
                    using (Bitmap same = Crop(source, 0, 300, 260, fh))
                    using (Bitmap far = Crop(source, 0, 30, 260, fh))
                    using (ManualLongAccumulator acc = new ManualLongAccumulator(initial, limits))
                    {
                        int dir;
                        int sameAdded = acc.AddFrame(same, out dir);
                        bool sameQuiet = sameAdded == 0 && dir == 0 && !acc.LastFrameUnmatched;
                        int farAdded = acc.AddFrame(far, out dir);
                        bool lostDetected = farAdded == 0 && dir == 0 && acc.LastFrameUnmatched && acc.LastFrameAmbiguous && acc.HasUnconfirmedSkipped;
                        AddCheck(r, "manual_matcher_distinguishes_unchanged_from_lost_overlap", sameQuiet && lostDetected,
                            "sameQuiet=" + sameQuiet + " lostDetected=" + lostDetected + " dir=" + dir);
                    }
                }
            });

            RunCheck(report, "manual_reverse_direction_gate", delegate(Dictionary<string, object> r)
            {
                using (Bitmap tile = MakePattern(260, 200, 41))
                using (Bitmap source = new Bitmap(260, 1000, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(source))
                    {
                        for (int y = 0; y < 1000; y += 200) g.DrawImageUnscaled(tile, 0, y);
                    }
                    using (Bitmap initial = Crop(source, 0, 200, 260, 220))
                    using (ManualLongAccumulator acc = new ManualLongAccumulator(initial, new ImageLimits()))
                    {
                        int dir;
                        int d1 = 0, d2 = 0, d3 = 0;
                        using (Bitmap f = Crop(source, 0, 300, 260, 220)) d1 = acc.AddFrame(f, 1, out dir);
                        using (Bitmap f = Crop(source, 0, 400, 260, 220)) d2 = acc.AddFrame(f, 1, out dir);
                        int beforeTotal = acc.TotalHeight, beforeView = acc.ViewTop;
                        using (Bitmap f = Crop(source, 0, 300, 260, 220)) d3 = acc.AddFrame(f, -1, out dir);
                        bool gated = d1 == 100 && d2 == 100 && d3 == 0 && dir == -1 && acc.TotalHeight == beforeTotal
                            && acc.ViewTop == beforeView - 100 && !acc.LastFrameAmbiguous && acc.LastViewportChanged;
                        AddCheck(r, "manual_reverse_direction_gate_prevents_false_down_append", gated,
                            "added=" + d1 + "," + d2 + "," + d3 + " dir=" + dir + " total=" + acc.TotalHeight + " viewTop=" + acc.ViewTop + " ambiguous=" + acc.LastFrameAmbiguous);
                    }
                }
            });

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            string output = serializer.Serialize(report);
            try
            {
                StreamWriter writer = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
                writer.WriteLine(output);
                writer.Flush();
            }
            catch { }
            return (bool)report["ok"] ? 0 : 1;
        }

        public static int RunClipboardCheck()
        {
            Dictionary<string, object> report = new Dictionary<string, object>();
            report["ok"] = false;
            report["checks"] = new List<Dictionary<string, object>>();
            IDataObject previous = null;
            try { previous = Clipboard.GetDataObject(); } catch { }
            try
            {
                using (Bitmap source = MakePattern(120, 120, 21))
                using (Bitmap circle = ImageOperations.ApplyCircleMask(source))
                {
                    string encodeError;
                    byte[] png = ImageOperations.EncodePng(circle, true, out encodeError);
                    string writeError;
                    bool written = ClipboardWriter.TryWrite(circle, png, true, out writeError);
                    AddCheck(report, "clipboard_png_and_dib_write", written, written ? null : writeError);
                    if (written)
                    {
                        IDataObject current = Clipboard.GetDataObject();
                        bool hasPng = current != null && current.GetDataPresent("PNG");
                        bool hasDib = current != null && current.GetDataPresent(DataFormats.Dib);
                        bool hasBitmap = current != null && current.GetDataPresent(DataFormats.Bitmap);
                        AddCheck(report, "clipboard_formats_present", hasPng && hasDib && hasBitmap, "PNG=" + hasPng + " DIBV5=" + hasDib + " Bitmap=" + hasBitmap);
                        bool bytesOk = false;
                        if (hasPng)
                        {
                            object raw = current.GetData("PNG");
                            MemoryStream stream = raw as MemoryStream;
                            byte[] read = stream != null ? stream.ToArray() : (raw as byte[]);
                            if (read != null && read.Length == png.Length)
                            {
                                bytesOk = true;
                                for (int i = 0; i < read.Length; i++) if (read[i] != png[i]) { bytesOk = false; break; }
                            }
                        }
                        AddCheck(report, "clipboard_png_bytes_exact", bytesOk, null);
                    }
                    report["ok"] = true;
                    foreach (Dictionary<string, object> check in (List<Dictionary<string, object>>)report["checks"]) if (!(bool)check["ok"]) report["ok"] = false;
                }
            }
            catch (Exception ex)
            {
                AddCheck(report, "clipboard_exception", false, ex.GetType().Name + ": " + ex.Message);
                report["ok"] = false;
            }
            finally
            {
                if (previous != null) { try { Clipboard.SetDataObject(previous, true, 3, 80); } catch { } }
            }
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            try
            {
                StreamWriter writer = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
                writer.WriteLine(serializer.Serialize(report));
                writer.Flush();
            }
            catch { }
            return (bool)report["ok"] ? 0 : 1;
        }

        public static int RunLayoutCheck()
        {
            Dictionary<string, object> report = new Dictionary<string, object>();
            report["ok"] = false;
            report["checks"] = new List<Dictionary<string, object>>();
            try
            {
                // Small rectangular capture: the floating command dock must sit directly below,
                // centered under the visible image.
                using (Bitmap small = MakePattern(600, 400, 31))
                using (AnnotationEditorForm form = new AnnotationEditorForm(small, false, CaptureModes.Rectangle, null, null, null))
                {
                    form.Opacity = 0.01;
                    form.Bounds = new Rectangle(0, 0, 1200, 800);
                    form.Show();
                    Application.DoEvents();
                    form.LayoutDockForTest();
                    Rectangle dock = form.DockBoundsForTest;
                    RectangleF image = form.ImageBoundsForTest;
                    int formW = form.ClientSize.Width;
                    bool below = dock.Top >= image.Bottom - 1 && dock.Top <= image.Bottom + (int)(30 * form.UiScaleForTest);
                    bool centered = Math.Abs((dock.Left + dock.Width / 2) - (formW / 2)) <= 2;
                    bool inside = dock.Left >= 0 && dock.Right <= formW && dock.Bottom <= form.ClientSize.Height;
                    AddCheck(report, "dock_directly_below_centered_under_rectangle", below && centered && inside, "imageBottom=" + image.Bottom + " dock=" + dock + " formW=" + formW);
                    string selectLabel = form.ToolButtonTextForTest(EditorTool.Select), arrowLabel = form.ToolButtonTextForTest(EditorTool.Arrow);
                    bool labelsDistinct = (selectLabel == "选择" || selectLabel == "Select") && arrowLabel == "↗" && selectLabel != arrowLabel;
                    AddCheck(report, "editor_select_tool_label_is_distinct_from_arrow_tool", labelsDistinct, "select='" + selectLabel + "' arrow='" + arrowLabel + "'");
                    form.Close();
                    Application.DoEvents();
                }
                // Full-screen-sized capture: no room below, so the dock anchors bottom center over the stage.
                using (Bitmap full = MakePattern(1200, 800, 32))
                using (AnnotationEditorForm form = new AnnotationEditorForm(full, false, CaptureModes.Fullscreen, null, null, null))
                {
                    form.Opacity = 0.01;
                    form.Bounds = new Rectangle(0, 0, 1200, 800);
                    form.Show();
                    Application.DoEvents();
                    form.LayoutDockForTest();
                    Rectangle dock = form.DockBoundsForTest;
                    int formW = form.ClientSize.Width, formH = form.ClientSize.Height;
                    bool centered = Math.Abs((dock.Left + dock.Width / 2) - (formW / 2)) <= 2;
                    bool bottomAnchored = dock.Bottom <= formH && formH - dock.Bottom <= (int)(40 * form.UiScaleForTest) && dock.Bottom > formH - (int)(160 * form.UiScaleForTest);
                    bool coversStage = dock.Top < formH && dock.Width > 200;
                    AddCheck(report, "dock_bottom_centered_for_fullscreen", centered && bottomAnchored && coversStage, "dock=" + dock + " form=" + formW + "x" + formH);
                    form.Close();
                    Application.DoEvents();
                }
                // Narrow window: controls wrap into extra centered lines inside the rounded dock.
                using (Bitmap small = MakePattern(500, 300, 33))
                using (AnnotationEditorForm form = new AnnotationEditorForm(small, false, CaptureModes.Rectangle, null, null, null))
                {
                    form.Opacity = 0.01;
                    form.Bounds = new Rectangle(0, 0, 700, 760);
                    form.Show();
                    Application.DoEvents();
                    form.LayoutDockForTest();
                    Rectangle dock = form.DockBoundsForTest;
                    bool wrapped = form.Row1HeightForTest > (int)(48 * form.UiScaleForTest);
                    bool inside = dock.Left >= 0 && dock.Right <= form.ClientSize.Width && dock.Bottom <= form.ClientSize.Height;
                    AddCheck(report, "dock_wraps_inside_narrow_window", wrapped && inside, "row1Height=" + form.Row1HeightForTest + " dock=" + dock);
                    form.Close();
                    Application.DoEvents();
                }
                // Long-image editor: the overview rail is visible above the dock and scrolling to
                // the end leaves the final pixels above the floating command dock.
                using (Bitmap tall = MakePattern(300, 2400, 35))
                using (AnnotationEditorForm form = new AnnotationEditorForm(tall, false, CaptureModes.Long, null, null, null, "超长图预告：确认后保存原图并分片", "保存目录：C:\\Pictures\\DSH Screenshots"))
                {
                    form.Opacity = 0.01;
                    form.Bounds = new Rectangle(0, 0, 1200, 800);
                    form.Show();
                    Application.DoEvents();
                    form.LayoutDockForTest();
                    form.LayoutDockForTest();
                    Application.DoEvents();
                    Rectangle dock = form.DockBoundsForTest;
                    Rectangle nav = form.NavigatorBoundsForTest;
                    bool navOk = form.NavigatorVisibleForTest && nav.Width >= 40 && nav.Height >= 100
                        && nav.Left >= 0 && nav.Right <= form.ClientSize.Width && nav.Top >= 0 && nav.Bottom <= dock.Top;
                    AddCheck(report, "long_navigator_visible_above_dock", navOk, "navigator=" + nav + " dock=" + dock);
                    bool noticeOk = form.StatusTextForTest == "超长图预告：确认后保存原图并分片" && form.StatusTooltipForTest.Contains("C:\\Pictures\\DSH Screenshots");
                    AddCheck(report, "long_oversized_notice_visible_with_folder_tooltip", noticeOk, "status=" + form.StatusTextForTest);
                    form.LayoutDockForTest();
                    form.ScrollCanvasToEndForTest();
                    Application.DoEvents();
                    form.LayoutDockForTest();
                    form.ScrollCanvasToEndForTest();
                    RectangleF imageEnd = form.ImageBoundsForTest;
                    bool clearsDock = imageEnd.Bottom <= dock.Top + 1f && imageEnd.Bottom >= dock.Top - (int)(24 * form.UiScaleForTest);
                    AddCheck(report, "long_dock_does_not_cover_image_end", clearsDock, "imageBottom=" + imageEnd.Bottom + " dockTop=" + dock.Top);
                    form.ScrollCanvasToStartForTest();
                    Application.DoEvents();
                    form.Close();
                    Application.DoEvents();
                }
                {
                    Rectangle selection = new Rectangle(300, 180, 900, 520);
                    Rectangle monitor = new Rectangle(0, 0, 1920, 1080);
                    Rectangle avoid = new Rectangle(390, 708, 720, 102);
                    using (LongPreviewForm preview = new LongPreviewForm())
                    {
                        preview.PositionNear(selection, monitor, avoid);
                        bool placed = monitor.Contains(preview.Bounds) && !preview.Bounds.IntersectsWith(selection) && !preview.Bounds.IntersectsWith(avoid);
                        preview.Opacity = 0.01;
                        preview.Show();
                        Application.DoEvents();
                        using (Bitmap snapshot = MakePattern(180, 520, 36))
                        using (Bitmap copy = new Bitmap(snapshot))
                        {
                            preview.UpdatePreview(copy, 60, 180, 520);
                            Application.DoEvents();
                            bool has = preview.HasPreviewForTest && preview.Visible && preview.Width >= 280 && preview.Height >= 400;
                            using (Bitmap shot = new Bitmap(preview.Width, preview.Height))
                            {
                                preview.DrawToBitmap(shot, new Rectangle(0, 0, preview.Width, preview.Height));
                            }
                            AddCheck(report, "long_live_preview_placed_outside_and_renders", placed && has, "preview=" + preview.Bounds + " selection=" + selection + " avoid=" + avoid);
                        }
                        preview.Close();
                        Application.DoEvents();
                    }
                }
                using (WheelInputWatcher watcher = new WheelInputWatcher())
                {
                    bool installed = watcher.Install();
                    bool recentEmpty = watcher.RecentDeltaSign(900) == 0;
                    watcher.Dispose();
                    AddCheck(report, "wheel_direction_watcher_installs_and_releases", installed && recentEmpty, "installed=" + installed + " recentEmpty=" + recentEmpty);
                }
                {
                    bool splittable, narrowSplittable;
                    int tiles = HelperApp.EstimateLongTileCount(1080, 9000, new ImageLimits(), out splittable);
                    HelperApp.EstimateLongTileCount(10000, 9000, new ImageLimits(), out narrowSplittable);
                    AddCheck(report, "long_oversize_tiling_estimate", splittable && !narrowSplittable && tiles == 3, "tiles=" + tiles + " splittable=" + splittable + " narrowSplittable=" + narrowSplittable);
                }
                // Scrolling-control card: explicit preparation state, keyboard shortcuts, recovery
                // callbacks, cancel confirmation, and a placement outside the selected region.
                {
                    int startManualCount = 0, startAutoCount = 0, toggleCount = 0, finishCount = 0, reselectCount = 0, cancelRequestedCount = 0, cancelAbortedCount = 0, cancelConfirmedCount = 0;
                    using (LongControlsForm bar = new LongControlsForm(
                        delegate { startManualCount++; }, delegate { startAutoCount++; }, delegate { toggleCount++; }, delegate { finishCount++; }, delegate { reselectCount++; },
                        delegate { cancelRequestedCount++; }, delegate { cancelAbortedCount++; }, delegate { cancelConfirmedCount++; }))
                    {
                        bar.Opacity = 0.01;
                        Rectangle selection = new Rectangle(260, 140, 780, 480);
                        Rectangle monitor = new Rectangle(0, 0, 1920, 1080);
                        bar.PositionNear(selection, monitor);
                        bar.ShowPreparing(selection.Width, selection.Height);
                        bar.Show();
                        Application.DoEvents();
                        Rectangle bPrimary = bar.PrimaryBoundsForTest, bSecondary = bar.SecondaryBoundsForTest, bTertiary = bar.TertiaryBoundsForTest, bQuaternary = bar.QuaternaryBoundsForTest;
                        bool buttonsLaidOut = bPrimary.Width > 0 && bSecondary.Width > 0 && bTertiary.Width > 0 && bQuaternary.Width > 0
                            && bPrimary.Left >= 0 && bQuaternary.Right <= bar.ClientSize.Width && bQuaternary.Bottom <= bar.ClientSize.Height
                            && bPrimary.Top == bSecondary.Top && bSecondary.Top == bTertiary.Top && bTertiary.Top == bQuaternary.Top
                            && bPrimary.Right <= bSecondary.Left && bSecondary.Right <= bTertiary.Left && bTertiary.Right <= bQuaternary.Left;
                        bool prepared = bar.PhaseForTest == LongControlsPhase.Preparing && bar.PrimaryVisibleForTest
                            && bar.PrimaryHeightForTest >= (int)(36 * bar.UiScaleForTest) && bar.SecondaryEnabledForTest && bar.PlacedOutsideSelectionForTest
                            && bar.TertiaryVisibleForTest && bar.QuaternaryVisibleForTest && buttonsLaidOut
                            && !bar.Bounds.IntersectsWith(selection) && monitor.Contains(bar.Bounds) && bar.KeyboardHookInstalledForTest;
                        bar.ClickPrimaryForTest();
                        bool startManualOk = startManualCount == 1;
                        bar.ShowManual("已捕获 2 屏 · 约 1,000 px");
                        bool manualOk = bar.PhaseForTest == LongControlsPhase.Manual && !bar.SecondaryVisibleForTest && !bar.QuaternaryVisibleForTest
                            && bar.TitleForTest.Contains("手动");
                        bar.ShowManual("已捕获 2 屏 · 约 1,000 px", true);
                        bool manualAmbiguityOk = bar.PhaseForTest == LongControlsPhase.Manual && bar.PrimaryVisibleForTest
                            && bar.TitleForTest.Contains("相似");
                        bar.ClickPrimaryForTest();
                        bool manualFinishOk = finishCount == 1;
                        bar.ShowPreparing(selection.Width, selection.Height);
                        bar.ClickSecondaryForTest();
                        bool startAutoOk = startAutoCount == 1;
                        bar.ShowScrolling("已捕获 2 屏 · 约 1,000 px", true);
                        bool scrollingOk = bar.PhaseForTest == LongControlsPhase.Scrolling && bar.SecondaryEnabledForTest && bar.MetaForTest.Contains("1,000");
                        bar.ClickSecondaryForTest();
                        bool finishOk = finishCount == 2;
                        bar.ShowPaused("已捕获 2 屏 · 约 1,000 px", true);
                        bool pausedOk = bar.PhaseForTest == LongControlsPhase.Paused && bar.TitleForTest.Contains("暂停");
                        bar.ClickPrimaryForTest();
                        bool resumeOk = toggleCount == 1;
                        bar.ShowScrolling("已捕获 2 屏 · 约 1,000 px", true);
                        bar.HandleKeyForTest(Keys.Space);
                        bool spaceOk = toggleCount == 2;
                        bar.HandleKeyForTest(Keys.Escape);
                        bool escapeOk = cancelRequestedCount == 1;
                        bar.ShowError("未检测到页面滚动", "可能已到底部，或中心点不在可滚动区域。");
                        bool errorOk = bar.PhaseForTest == LongControlsPhase.Error && bar.TertiaryVisibleForTest && !bar.SecondaryVisibleForTest;
                        bar.ClickPrimaryForTest();
                        bool reselectOk = reselectCount == 1;
                        bar.ShowCancelConfirm(3);
                        bool confirmOk = bar.PhaseForTest == LongControlsPhase.ConfirmCancel && bar.TertiaryTextForTest.Length > 0;
                        bar.ClickTertiaryForTest();
                        bool discardOk = cancelConfirmedCount == 1;
                        bar.ShowCancelConfirm(3);
                        bar.ClickPrimaryForTest();
                        bool keepOk = cancelAbortedCount == 1;
                        bar.ShowGenerating(LongEndReason.AutoBottom, 5, 4500);
                        bool generatingOk = bar.PhaseForTest == LongControlsPhase.Generating && !bar.PrimaryVisibleForTest && bar.TitleForTest.Contains("底部") && bar.MetaForTest.Contains("4,500");
                        bar.PositionNear(monitor, monitor);
                        bool fallbackOk = !bar.PlacedOutsideSelectionForTest && monitor.Contains(bar.Bounds);
                        AddCheck(report, "long_controls_states_callbacks_and_escape_paths", prepared && startManualOk && manualOk && manualAmbiguityOk && manualFinishOk && startAutoOk && scrollingOk && finishOk && pausedOk && resumeOk && spaceOk && escapeOk && errorOk && reselectOk && confirmOk && discardOk && keepOk && generatingOk,
                            "prepared=" + prepared + " buttons=" + bPrimary + "," + bSecondary + "," + bTertiary + "," + bQuaternary + " startManual=" + startManualOk + " manual=" + manualOk + " manualAmbiguity=" + manualAmbiguityOk + " manualFinish=" + manualFinishOk + " startAuto=" + startAutoOk + " scrolling=" + scrollingOk + " finish=" + finishOk + " paused=" + pausedOk + " resume=" + resumeOk + " space=" + spaceOk + " escape=" + escapeOk + " error=" + errorOk + " reselect=" + reselectOk + " confirm=" + confirmOk + " discard=" + discardOk + " keep=" + keepOk + " generating=" + generatingOk);
                        AddCheck(report, "long_controls_fallback_pins_inside_full_screen_selection", fallbackOk, "bounds=" + bar.Bounds + " monitor=" + monitor);
                    }
                }
                // Confirm must invoke the pre-close callback while the editor is still visible
                // so DSH can be restored while the helper still owns foreground activation.
                using (Bitmap small = MakePattern(320, 220, 34))
                {
                    AnnotationEditorForm form = null;
                    bool beforeCalled = false, visibleDuringBefore = false;
                    form = new AnnotationEditorForm(small, false, CaptureModes.Rectangle, null,
                        delegate { beforeCalled = true; visibleDuringBefore = form != null && !form.IsDisposed && form.Visible; },
                        null);
                    using (form)
                    {
                        form.Opacity = 0.01;
                        form.Bounds = new Rectangle(0, 0, 900, 700);
                        form.Show();
                        Application.DoEvents();
                        form.ConfirmForTest();
                        bool confirmed = form.Confirmed && form.ResultBitmap != null;
                        if (form.ResultBitmap != null) { form.ResultBitmap.Dispose(); form.ResultBitmap = null; }
                        AddCheck(report, "confirm_restores_before_closing_editor", beforeCalled && visibleDuringBefore && confirmed, "beforeCalled=" + beforeCalled + " visibleDuring=" + visibleDuringBefore + " confirmed=" + confirmed);
                    }
                }
                report["ok"] = true;
                foreach (Dictionary<string, object> check in (List<Dictionary<string, object>>)report["checks"]) if (!(bool)check["ok"]) report["ok"] = false;
            }
            catch (Exception ex)
            {
                AddCheck(report, "layout_exception", false, ex.GetType().Name + ": " + ex.Message);
                report["ok"] = false;
            }
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            try
            {
                StreamWriter writer = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
                writer.WriteLine(serializer.Serialize(report));
                writer.Flush();
            }
            catch { }
            return (bool)report["ok"] ? 0 : 1;
        }

        public static int RunFocusCheck()
        {
            Dictionary<string, object> report = new Dictionary<string, object>();
            report["ok"] = false;
            report["checks"] = new List<Dictionary<string, object>>();
            try
            {
                using (Form target = new Form())
                using (Form editor = new Form())
                using (Form other = new Form())
                {
                    target.Text = "target"; target.Opacity = 0.01; target.ShowInTaskbar = false; target.StartPosition = FormStartPosition.Manual; target.Bounds = new Rectangle(100, 100, 360, 260);
                    editor.Text = "editor"; editor.Opacity = 0.01; editor.ShowInTaskbar = false; editor.TopMost = true; editor.StartPosition = FormStartPosition.Manual; editor.Bounds = new Rectangle(120, 120, 400, 300);
                    other.Text = "other"; other.Opacity = 0.01; other.ShowInTaskbar = false; other.StartPosition = FormStartPosition.Manual; other.Bounds = new Rectangle(150, 150, 320, 240);
                    target.Show();
                    editor.Show();
                    editor.Activate();
                    Application.DoEvents();
                    bool forced = HelperApp.ForceForeground(target.Handle);
                    Application.DoEvents();
                    bool foreground = NativeMethods.GetForegroundWindow() == target.Handle;
                    AddCheck(report, "restore_while_editor_is_foreground", forced && foreground, "forced=" + forced + " foreground=" + foreground);
                    editor.Hide();
                    other.Show();
                    other.Activate();
                    Application.DoEvents();
                    target.WindowState = FormWindowState.Minimized;
                    Application.DoEvents();
                    bool restored = HelperApp.ForceForeground(target.Handle);
                    Application.DoEvents();
                    bool notMinimized = !NativeMethods.IsIconic(target.Handle);
                    bool nowForeground = NativeMethods.GetForegroundWindow() == target.Handle;
                    AddCheck(report, "restore_minimized_window_from_background", restored && notMinimized && nowForeground, "restored=" + restored + " notMinimized=" + notMinimized + " foreground=" + nowForeground);
                    other.Close();
                }
                report["ok"] = true;
                foreach (Dictionary<string, object> check in (List<Dictionary<string, object>>)report["checks"]) if (!(bool)check["ok"]) report["ok"] = false;
            }
            catch (Exception ex)
            {
                AddCheck(report, "focus_exception", false, ex.GetType().Name + ": " + ex.Message);
                report["ok"] = false;
            }
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            try
            {
                StreamWriter writer = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
                writer.WriteLine(serializer.Serialize(report));
                writer.Flush();
            }
            catch { }
            return (bool)report["ok"] ? 0 : 1;
        }
    }
}
