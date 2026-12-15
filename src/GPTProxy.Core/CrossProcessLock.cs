namespace GPTProxy.Core;

/// <summary>
/// 跨进程互斥：两个 GPTProxy 实例（比如连续双击两次快捷方式）同时写环境变量时，
/// 后一个会把前一个写入的值当成“用户原值”记进快照，还原后就把代理变量永久留在了注册表里。
/// 启动流程用这把锁串起来，同一时刻只允许一个实例做「写 → 启动 → 还原」。
/// </summary>
internal static class CrossProcessLock
{
    public static IDisposable? Acquire(string name, int timeoutMs)
    {
        try
        {
            var mutex = new Mutex(initiallyOwned: false, name);
            bool acquired;
            try
            {
                acquired = mutex.WaitOne(timeoutMs);
            }
            catch (AbandonedMutexException)
            {
                // 上一个持有者异常退出，锁已经归我们
                acquired = true;
            }

            if (!acquired)
            {
                mutex.Dispose();
                return null;
            }

            return new Releaser(mutex);
        }
        catch
        {
            // 创建 / 等待失败时退化为不加锁，不能因为锁的问题让用户启动不了
            return null;
        }
    }

    private sealed class Releaser : IDisposable
    {
        private readonly Mutex _mutex;

        public Releaser(Mutex mutex) => _mutex = mutex;

        public void Dispose()
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch
            {
                // 未持有锁时忽略
            }

            _mutex.Dispose();
        }
    }
}
