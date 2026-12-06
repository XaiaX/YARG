#pragma once

#include <atomic>
#if defined(__linux__)
#include <cerrno>
#include <semaphore.h>
#include <system_error>
#else
#include <semaphore>
#endif

namespace yarg::audio {

// One consumer, any number of producers. A wake remains pending even when
// the mixer worker has checked the watermark but has not yet gone to sleep.
class RefillSignal {
public:
#if defined(__linux__)
    // The Ubuntu 20.04 build uses GCC 10, which lacks std::binary_semaphore.
    RefillSignal() {
        if (sem_init(&semaphore_, 0, 0) != 0) {
            throw std::system_error(errno, std::generic_category(), "sem_init");
        }
    }
    ~RefillSignal() { sem_destroy(&semaphore_); }
#endif

    void signal() noexcept {
        if (pending_.exchange(true, std::memory_order_acq_rel)) return;
#if defined(__linux__)
        sem_post(&semaphore_);
#else
        semaphore_.release();
#endif
    }

    void wait() noexcept {
#if defined(__linux__)
        while (sem_wait(&semaphore_) != 0 && errno == EINTR) {}
#else
        semaphore_.acquire();
#endif
        // Acquire even a coalesced signal issued just after the semaphore wait.
        pending_.exchange(false, std::memory_order_acq_rel);
    }

private:
    static_assert(std::atomic<bool>::is_always_lock_free);
    std::atomic<bool> pending_{false};
#if defined(__linux__)
    sem_t semaphore_;
#else
    std::binary_semaphore semaphore_{0};
#endif
};

} // namespace yarg::audio
