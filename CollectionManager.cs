using System;
using System.Collections;
using System.Collections.Specialized;
using System.Reflection;

namespace VirtualizingItemsPanelScrollByPixel
{
    internal class CollectionManager
    {
        private MethodInfo _counter;
        private MethodInfo _indexer;
        private IList _sourceList;
        private object _source;

        public event NotifyCollectionChangedEventHandler CollectionChanged;
        
        public object Source => _source;

        public object this[int index] => _sourceList != null ? _sourceList[index] : _indexer.Invoke(_source, new object[] { index });

        public int Count => _sourceList?.Count ?? (int)_counter.Invoke(_source, null);

        public CollectionManager(object collection)
        {
            switch (collection)
            {
                case null:
                    throw new NullReferenceException();

                case IList list:
                    _sourceList = list;
                    break;

                default:
                    {
                        Type t = collection.GetType();
                        _indexer = t.GetMethod("get_Item") ?? t.GetMethod("Get");
                        _counter = t.GetMethod("get_Count") ?? t.GetMethod("get_Length");

                        if (_counter == null || _indexer == null)
                        {
                            throw new ArgumentException("The source object must be a collection with indexer support");
                        }

                        break;
                    }
            }

            _source = collection;

            if (_source is INotifyCollectionChanged sCollectionChanged)
            {
                sCollectionChanged.CollectionChanged += CollectionChanged_CollectionChanged;
            }
        }

        public object GetItem(int index) => this[index];

        public int CheckIndex(int index)
        {
            int count = Count;
            return index < 0 ? 0 : index < count ? index : count - 1;
        }

        private void CollectionChanged_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            CollectionChanged?.Invoke(sender, e);
        }

        public int IndexOf(object item)
        {
            if (_sourceList != null)
            {
                return _sourceList.IndexOf(item);
            }

            if (_indexer != null)
            {
                int count = Count;
                for (int i = 0; i < count; i++)
                {
                    if (_indexer.Invoke(_source, new object[] { i }) == item)
                    {
                        return i;
                    }
                }
            }

            return -1;
        }

        public void Dispose()
        {
            _counter = null;
            _indexer = null;
            _sourceList = null;
            _source = null;

            if (_source is INotifyCollectionChanged sCollectionChanged)
            {
                sCollectionChanged.CollectionChanged -= CollectionChanged_CollectionChanged;
            }
        }
    }
}
