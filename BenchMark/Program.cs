using BenchmarkDotNet.Running;
using System.Runtime.CompilerServices;

namespace BenchMark
{
    public static class Program
    {
        private static void Main()
        {
            RunTest<SealingTest>();

            Console.ReadKey();
        }

        public static void RunTest<T>() 
        {
            foreach(var method in typeof(T).GetMethods()) RuntimeHelpers.PrepareMethod(method.MethodHandle);

            BenchmarkRunner.Run<T>();
        }
    }
}