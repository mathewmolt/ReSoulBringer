// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Soulbringer.Import
{
    // What a running conversion tells the outside: its messages, and how far the current part is. The importers count
    // their files through it, from several threads at once.
    public class ImportJob
    {
        public Action<string> Say = Console.WriteLine;
        public volatile bool Cancelled;
        int total, done;

        // A part begins: `files` steps follow.
        public void Begin(int files)
        {
            Interlocked.Exchange(ref done, 0);
            Interlocked.Exchange(ref total, files);
        }

        // One file is finished. Ends the conversion here when the player has cancelled it.
        public void Step()
        {
            Interlocked.Increment(ref done);
            if (Cancelled)
                throw new OperationCanceledException();
        }

        // A part of independent files, several at a time. A file that cannot be converted is named and counted; a disk
        // that cannot be written ends the conversion. Returns how many failed.
        public int Each(List<string> names, Action<int> convert)
        {
            Begin(names.Count);
            int failures = 0;
            try
            {
                Parallel.For(0, names.Count, i =>
                {
                    if (Cancelled)
                        return;
                    try
                    {
                        convert(i);
                    }
                    catch (Exception e) when (!DiskFault(e))
                    {
                        Line("{0}: FAILED: {1}", names[i], e.Message);
                        Interlocked.Increment(ref failures);
                    }
                    Interlocked.Increment(ref done);
                });
            }
            catch (AggregateException e)
            {
                throw new IOException(e.InnerException.Message, e.InnerException);
            }
            if (Cancelled)
                throw new OperationCanceledException();
            return failures;
        }

        static bool DiskFault(Exception e)
        {
            return e is UnauthorizedAccessException
                || (e is IOException && !(e is FileNotFoundException) && !(e is DirectoryNotFoundException) && !(e is EndOfStreamException));
        }

        // 0..1 of the current part.
        public float Fraction()
        {
            int t = Volatile.Read(ref total);
            return t <= 0 ? 0 : Math.Min(1f, Volatile.Read(ref done) / (float)t);
        }

        public void Line(string format, params object[] args)
        {
            Say(string.Format(format, args));
        }
    }
}
