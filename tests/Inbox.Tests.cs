using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
namespace Overwatch.Comms
{
    public static class InboxTests
    {
        public static string Run()
        {
            var inbox=new BoundedInbox<int>(4);var output=new List<int>();
            for(int i=0;i<10;i++)inbox.Push(i);
            if(inbox.Drain(output,2)!=2||!output.SequenceEqual(new[]{6,7})||inbox.Dropped!=6)throw new Exception("Bounded FIFO and drain budget failed.");
            inbox.Drain(output,100);if(!output.SequenceEqual(new[]{6,7,8,9}))throw new Exception("Deferred events lost ordering.");
            inbox.Clear();output.Clear();
            Parallel.For(0,5000,i=>inbox.Push(i));inbox.Drain(output,100);
            if(output.Count!=4||output.Distinct().Count()!=4)throw new Exception("Concurrent producers corrupted the inbox.");
            return "Inbox: overload eviction, ordered budgeted draining, and concurrent producers passed.";
        }
    }
}
