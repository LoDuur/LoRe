package main

import (
	"sync/atomic"
	"testing"
	"time"

	"github.com/LoDuur/LoSpoof/internal/roblox"
	"github.com/LoDuur/LoSpoof/internal/roblox/publish"
)

func TestCheckAudioQuota(t *testing.T) {
	loaded := audioQuotaStatus{State: audioQuotaLoaded, Used: 3, Capacity: 10}
	if err := checkAudioQuota(loaded, 7); err != nil {
		t.Fatalf("7 of 7 remaining should pass, got %v", err)
	}
	if err := checkAudioQuota(loaded, 12); err == nil || err.Error() != "Not enough audio quota: need 12, have 7." {
		t.Fatalf("unexpected shortfall error %v", err)
	}
	if err := checkAudioQuota(audioQuotaStatus{State: audioQuotaFailed}, 1); err != errAudioQuotaUnknown {
		t.Fatalf("failed fetch should be unknown, got %v", err)
	}
	if err := checkAudioQuota(audioQuotaStatus{}, 1); err != errAudioQuotaUnknown {
		t.Fatalf("missing quota should be unknown, got %v", err)
	}
}

func TestAudioQuotaTrackerDebouncesAndMapsAuthErrors(t *testing.T) {
	var fetchCount atomic.Int32
	tracker := newAudioQuotaTracker(func(*roblox.Client) (*publish.AssetQuota, error) {
		fetchCount.Add(1)
		return nil, publish.ErrQuotaUnauthorized
	})
	client := newTestClient(1)

	for range 5 {
		tracker.refresh(client)
	}
	deadline := time.Now().Add(time.Second)
	for {
		if status, _ := tracker.status(1); status.State == audioQuotaReloginNeeded {
			break
		}
		if time.Now().After(deadline) {
			t.Fatal("quota never reached reloginNeeded")
		}
		time.Sleep(5 * time.Millisecond)
	}

	tracker.refresh(client)
	time.Sleep(50 * time.Millisecond)
	if got := fetchCount.Load(); got != 1 {
		t.Fatalf("expected 1 fetch inside the debounce window, got %d", got)
	}

	tracker.remove(1)
	if _, exists := tracker.status(1); exists {
		t.Fatal("removed account should have no quota")
	}
}
