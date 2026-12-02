package main

import (
	"errors"
	"fmt"
	"sync"
	"time"

	"github.com/LoDuur/LoSpoof/internal/color"
	"github.com/LoDuur/LoSpoof/internal/roblox"
	"github.com/LoDuur/LoSpoof/internal/roblox/publish"
)

const audioQuotaDebounce = 5 * time.Second

const (
	audioQuotaLoading       = "loading"
	audioQuotaLoaded        = "loaded"
	audioQuotaFailed        = "failed"
	audioQuotaReloginNeeded = "reloginNeeded"
)

var errAudioQuotaUnknown = errors.New("Audio quota is unknown. Starting anyway.")

type audioQuotaStatus struct {
	State    string `json:"state"`
	Used     int    `json:"used"`
	Capacity int    `json:"capacity"`
	ResetsAt int64  `json:"resetsAt,omitempty"`
	Error    string `json:"error,omitempty"`
}

func (s audioQuotaStatus) remaining() int {
	return max(s.Capacity-s.Used, 0)
}

type audioQuotaEntry struct {
	last        audioQuotaStatus
	isFetching  bool
	isScheduled bool
	lastFetchAt time.Time
}

func (e *audioQuotaEntry) status() audioQuotaStatus {
	if e.isFetching || e.last.State == "" {
		loading := e.last
		loading.State = audioQuotaLoading
		return loading
	}
	return e.last
}

type audioQuotaTracker struct {
	mu      sync.Mutex
	entries map[int64]*audioQuotaEntry
	fetch   func(*roblox.Client) (*publish.AssetQuota, error)
}

func newAudioQuotaTracker(fetch func(*roblox.Client) (*publish.AssetQuota, error)) *audioQuotaTracker {
	return &audioQuotaTracker{entries: make(map[int64]*audioQuotaEntry), fetch: fetch}
}

func (t *audioQuotaTracker) refresh(c *roblox.Client) {
	t.mu.Lock()
	defer t.mu.Unlock()
	entry, exists := t.entries[c.UserInfo.ID]
	if !exists {
		entry = &audioQuotaEntry{}
		t.entries[c.UserInfo.ID] = entry
	}
	if entry.isScheduled {
		return
	}
	entry.isScheduled = true
	t.schedule(c, entry, max(time.Until(entry.lastFetchAt.Add(audioQuotaDebounce)), 0))
}

func (t *audioQuotaTracker) schedule(c *roblox.Client, entry *audioQuotaEntry, delay time.Duration) {
	time.AfterFunc(delay, func() { t.run(c, entry) })
}

func (t *audioQuotaTracker) run(c *roblox.Client, entry *audioQuotaEntry) {
	t.mu.Lock()
	if t.entries[c.UserInfo.ID] != entry {
		t.mu.Unlock()
		return
	}
	if entry.isFetching {
		t.schedule(c, entry, audioQuotaDebounce)
		t.mu.Unlock()
		return
	}
	entry.isScheduled = false
	entry.isFetching = true
	entry.lastFetchAt = time.Now()
	t.mu.Unlock()

	next := newAudioQuotaStatus(t.fetch(c))

	t.mu.Lock()
	defer t.mu.Unlock()
	if t.entries[c.UserInfo.ID] != entry {
		return
	}
	previous := entry.last
	entry.isFetching = false
	entry.last = next
	logAudioQuotaChange(c.UserInfo.Username, previous, next)
}

func (t *audioQuotaTracker) status(userID int64) (audioQuotaStatus, bool) {
	t.mu.Lock()
	defer t.mu.Unlock()
	entry, exists := t.entries[userID]
	if !exists {
		return audioQuotaStatus{}, false
	}
	return entry.status(), true
}

func (t *audioQuotaTracker) lastKnown(userID int64) audioQuotaStatus {
	t.mu.Lock()
	defer t.mu.Unlock()
	if entry, exists := t.entries[userID]; exists {
		return entry.last
	}
	return audioQuotaStatus{}
}

func (t *audioQuotaTracker) remove(userID int64) {
	t.mu.Lock()
	defer t.mu.Unlock()
	delete(t.entries, userID)
}

func newAudioQuotaStatus(quota *publish.AssetQuota, err error) audioQuotaStatus {
	if errors.Is(err, publish.ErrQuotaUnauthorized) {
		return audioQuotaStatus{State: audioQuotaReloginNeeded, Error: "Re-login needed"}
	}
	if err != nil {
		return audioQuotaStatus{State: audioQuotaFailed, Error: err.Error()}
	}
	status := audioQuotaStatus{State: audioQuotaLoaded, Used: quota.Usage, Capacity: quota.Capacity}
	if quota.ExpirationTime != nil {
		status.ResetsAt = quota.ExpirationTime.Unix()
	}
	return status
}

func logAudioQuotaChange(username string, previous, next audioQuotaStatus) {
	if next.State != audioQuotaLoaded {
		return
	}
	if previous.State == audioQuotaLoaded && previous.Used == next.Used && previous.Capacity == next.Capacity {
		return
	}
	color.Info.Println(fmt.Sprintf("Audio quota for @%s: %d / %d remaining.", username, next.remaining(), next.Capacity))
	if next.remaining() == 0 {
		color.Warn.Println(fmt.Sprintf("@%s has no audio uploads left until the quota resets.", username))
	}
}

func checkAudioQuota(status audioQuotaStatus, needed int) error {
	if status.State != audioQuotaLoaded {
		return errAudioQuotaUnknown
	}
	if needed > status.remaining() {
		return fmt.Errorf("Not enough audio quota: need %d, have %d.", needed, status.remaining())
	}
	return nil
}
