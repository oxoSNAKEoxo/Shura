using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Operations;
using Microsoft.VisualStudio.Text.Tagging;
using Microsoft.VisualStudio.Utilities;
using Forms = System.Windows.Forms;

namespace Shura.HlslPalettePicker
{
    [Export(typeof(IViewTaggerProvider))]
    [ContentType("text")]
    [TextViewRole(PredefinedTextViewRoles.Document)]
    [TextViewRole(PredefinedTextViewRoles.Editable)]
    [TagType(typeof(IntraTextAdornmentTag))]
    internal sealed class PaletteTaggerProvider : IViewTaggerProvider
    {
        private readonly ITextDocumentFactoryService documents;
        private readonly ITextUndoHistoryRegistry undoHistories;

        [ImportingConstructor]
        public PaletteTaggerProvider(ITextDocumentFactoryService documents, ITextUndoHistoryRegistry undoHistories)
        {
            this.documents = documents;
            this.undoHistories = undoHistories;
        }

        public ITagger<T> CreateTagger<T>(ITextView view, ITextBuffer buffer) where T : ITag
        {
            if (!(view is IWpfTextView wpfView) || buffer != view.TextBuffer
                || !documents.TryGetTextDocument(buffer, out ITextDocument document)
                || !Path.GetFileName(document.FilePath).EndsWith("_palette.hlsl", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return view.Properties.GetOrCreateSingletonProperty(() => new PaletteTagger(wpfView, undoHistories))
                as ITagger<T>;
        }
    }

    internal sealed class PaletteTagger : ITagger<IntraTextAdornmentTag>
    {
        private static readonly Regex CommentDelimiter = new Regex(@"/\*|\*/|//", RegexOptions.CultureInvariant);
        private readonly IWpfTextView view;
        private readonly ITextUndoHistoryRegistry undoHistories;
        private ITextSnapshot snapshot;
        private List<ITagSpan<IntraTextAdornmentTag>> tags;
        private int refreshPending;

        public PaletteTagger(IWpfTextView view, ITextUndoHistoryRegistry undoHistories)
        {
            this.view = view;
            this.undoHistories = undoHistories;
            snapshot = view.TextBuffer.CurrentSnapshot;
            view.TextBuffer.Changed += OnBufferChanged;
            view.Closed += OnViewClosed;
        }

        public event EventHandler<SnapshotSpanEventArgs> TagsChanged;

        public IEnumerable<ITagSpan<IntraTextAdornmentTag>> GetTags(NormalizedSnapshotSpanCollection spans)
        {
            if (spans.Count == 0)
                yield break;

            if (tags == null)
                tags = ReadTags(snapshot);

            ITextSnapshot requested = spans[0].Snapshot;
            foreach (ITagSpan<IntraTextAdornmentTag> tag in tags)
            {
                SnapshotSpan translated = tag.Span.TranslateTo(requested, SpanTrackingMode.EdgeExclusive);
                foreach (SnapshotSpan span in spans)
                {
                    if (span.Start <= translated.Start && translated.Start < span.End)
                    {
                        yield return new TagSpan<IntraTextAdornmentTag>(translated, tag.Tag);
                        break;
                    }
                }
            }
        }

        private List<ITagSpan<IntraTextAdornmentTag>> ReadTags(ITextSnapshot current)
        {
            var result = new List<ITagSpan<IntraTextAdornmentTag>>();
            bool insideComment = false;
            foreach (ITextSnapshotLine line in current.Lines)
            {
                string text = line.GetText();
                PaletteColor color = insideComment ? null : PaletteColor.Parse(text);
                if (color != null)
                {
                    var position = new SnapshotSpan(current, line.Start.Position + color.LiteralStart, 0);
                    var tag = new IntraTextAdornmentTag(CreateSwatch(line, color), null, PositionAffinity.Successor);
                    result.Add(new TagSpan<IntraTextAdornmentTag>(position, tag));
                }

                foreach (Match delimiter in CommentDelimiter.Matches(text))
                {
                    if (!insideComment && delimiter.Value == "//")
                        break;
                    if (delimiter.Value == "/*")
                        insideComment = true;
                    if (delimiter.Value == "*/")
                        insideComment = false;
                }
            }

            return result;
        }

        private Button CreateSwatch(ITextSnapshotLine line, PaletteColor color)
        {
            string label = $"{color.Name}  #{color.Preview.R:X2}{color.Preview.G:X2}{color.Preview.B:X2}";
            var chip = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(color.Preview.R, color.Preview.G, color.Preview.B)),
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2)
            };
            var template = new ControlTemplate(typeof(Button))
            {
                VisualTree = new FrameworkElementFactory(typeof(ContentPresenter))
            };
            var button = new Button
            {
                Width = 13,
                Height = 13,
                Margin = new Thickness(2, 0, 4, 0),
                Cursor = Cursors.Hand,
                Template = template,
                Content = chip,
                Focusable = false,
                ToolTip = label
            };
            AutomationProperties.SetName(button, label);
            button.Click += (_, __) => PickColor(line, color);
            return button;
        }

        private void PickColor(ITextSnapshotLine line, PaletteColor color)
        {
            ITextBuffer buffer = view.TextBuffer;
            ITextSnapshot original = line.Snapshot;
            if (buffer.CurrentSnapshot != original || buffer.IsReadOnly(line.Extent.Span))
                return;

            var owner = PresentationSource.FromVisual(view.VisualElement) as HwndSource;
            using (var dialog = new Forms.ColorDialog { Color = color.Preview, FullOpen = true })
            {
                if (owner == null || dialog.ShowDialog(new DialogOwner(owner.Handle)) != Forms.DialogResult.OK
                    || dialog.Color.ToArgb() == color.Preview.ToArgb() || buffer.CurrentSnapshot != original)
                {
                    return;
                }

                string[] channels = color.GetChannels(dialog.Color);
                ITextUndoHistory history = undoHistories.GetHistory(buffer) ?? undoHistories.RegisterHistory(buffer);
                using (ITextUndoTransaction transaction = history.CreateTransaction("Edit HLSL palette color"))
                using (ITextEdit edit = buffer.CreateEdit())
                {
                    int start = line.Start.Position;
                    if (edit.Replace(start + color.RedSpan.Index, color.RedSpan.Length, channels[0])
                        && edit.Replace(start + color.GreenSpan.Index, color.GreenSpan.Length, channels[1])
                        && edit.Replace(start + color.BlueSpan.Index, color.BlueSpan.Length, channels[2]))
                    {
                        edit.Apply();
                        if (!edit.Canceled)
                            transaction.Complete();
                    }
                }
            }
        }

        private void OnBufferChanged(object sender, TextContentChangedEventArgs args)
        {
            if (Interlocked.Exchange(ref refreshPending, 1) != 0)
                return;

            _ = view.VisualElement.Dispatcher.BeginInvoke(new Action(() =>
            {
                Interlocked.Exchange(ref refreshPending, 0);
                if (view.IsClosed || snapshot == view.TextBuffer.CurrentSnapshot)
                    return;

                snapshot = view.TextBuffer.CurrentSnapshot;
                tags = null;
                TagsChanged?.Invoke(this, new SnapshotSpanEventArgs(new SnapshotSpan(snapshot, 0, snapshot.Length)));
            }));
        }

        private void OnViewClosed(object sender, EventArgs args)
        {
            view.TextBuffer.Changed -= OnBufferChanged;
            view.Closed -= OnViewClosed;
        }

        private sealed class DialogOwner : Forms.IWin32Window
        {
            public DialogOwner(IntPtr handle) => Handle = handle;

            public IntPtr Handle { get; }
        }
    }
}
