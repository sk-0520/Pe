using System;
using System.Collections.Generic;
using System.Linq;
using ContentTypeTextNet.Pe.Bridge.Models;
using ContentTypeTextNet.Pe.Library.Common;
using ContentTypeTextNet.Pe.Library.Common.Linq;
using ContentTypeTextNet.Pe.Main.Models.Element.LauncherItemCustomize;
using ICSharpCode.AvalonEdit.Document;
using Microsoft.Extensions.Logging;

namespace ContentTypeTextNet.Pe.Main.ViewModels.LauncherItemCustomize
{
    public class LauncherItemCustomizeTagViewModel: LauncherItemCustomizeDetailViewModelBase, IFlushable
    {
        #region variable

        //TextDocument? _tagDocument;

        #endregion

        public LauncherItemCustomizeTagViewModel(LauncherItemCustomizeEditorElement model, IContextDispatcher contextDispatcher, TimeProvider timeProvider, ILoggerFactory loggerFactory)
            : base(model, contextDispatcher, loggerFactory)
        {
            TagDelayChanger = new DelayAction("タグ編集編集:" + Model.LauncherItemId.ToString(), TimeSpan.FromSeconds(3), timeProvider, LoggerFactory);
            TagDocument = new TextDocument(string.Join(Environment.NewLine, Model.TagItems));
            TagDocument.TextChanged += TagDocument_TextChanged;
        }

        #region property

        private DelayAction TagDelayChanger { get; }

        public TextDocument TagDocument { get; }

        #endregion

        #region command
        #endregion

        #region function

        [Obsolete]
        public IReadOnlyCollection<string> GetTagItems()
        {
            return TextUtility.ReadLines(TagDocument!.Text)
                .Where(i => !string.IsNullOrWhiteSpace(i))
                .Select(i => i.Trim())
                .ToArray()
            ;
        }

        void ChangedTag()
        {
            var tagItems = TextUtility.ReadLines(ContextDispatcher.Get(() => TagDocument.Text))
                .Where(i => !string.IsNullOrWhiteSpace(i))
                .Select(i => i.Trim())
            ;
            Model.TagItems.SetRange(tagItems);
        }

        #endregion

        #region CustomizeLauncherDetailViewModelBase

        protected override void Dispose(bool disposing)
        {
            if(!IsDisposed) {
                if(disposing) {
                    TagDelayChanger.Dispose();
                }
                TagDocument.TextChanged -= TagDocument_TextChanged;
            }
            base.Dispose(disposing);
        }

        protected override void InitializeCore()
        {
            //var tags = Model.LoadTags();
            //TagDocument = new TextDocument(string.Join(Environment.NewLine, tags));
        }

        #endregion

        #region IFlushable
        public void Flush()
        {
            TagDelayChanger.SafeFlush();
        }

        #endregion

        private void TagDocument_TextChanged(object? sender, EventArgs e)
        {
            TagDelayChanger.Callback(ChangedTag);
        }
    }
}
