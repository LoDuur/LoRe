package main

import (
	"errors"
	"sort"
	"sync"

	"github.com/LoDuur/LoSpoof/internal/roblox"
	"github.com/LoDuur/LoSpoof/internal/roblox/publish"
)

var errUnknownAccount = errors.New("unknown account")

type accountSummary struct {
	UserID      int64  `json:"userId"`
	Username    string `json:"username"`
	DisplayName string `json:"displayName"`
	HasAPIKey   bool   `json:"hasApiKey"`
	IsActive    bool   `json:"isActive"`

	AudioQuota *audioQuotaStatus `json:"audioQuota,omitempty"`
}

type accountRegistry struct {
	mu          sync.RWMutex
	clients     map[int64]*roblox.Client
	activeID    int64
	audioQuotas *audioQuotaTracker
}

func newAccountRegistry() *accountRegistry {
	return &accountRegistry{
		clients:     make(map[int64]*roblox.Client),
		audioQuotas: newAudioQuotaTracker(publish.AudioQuota),
	}
}

func (r *accountRegistry) add(c *roblox.Client) {
	r.mu.Lock()
	defer r.mu.Unlock()
	r.clients[c.UserInfo.ID] = c
	if r.activeID == 0 {
		r.activeID = c.UserInfo.ID
	}
}

func (r *accountRegistry) remove(userID int64) error {
	r.mu.Lock()
	defer r.mu.Unlock()
	if _, exists := r.clients[userID]; !exists {
		return errUnknownAccount
	}
	delete(r.clients, userID)
	r.audioQuotas.remove(userID)
	if r.activeID == userID {
		r.activeID = 0
	}
	return nil
}

func (r *accountRegistry) setActive(userID int64) error {
	r.mu.Lock()
	defer r.mu.Unlock()
	if _, exists := r.clients[userID]; !exists {
		return errUnknownAccount
	}
	r.activeID = userID
	return nil
}

func (r *accountRegistry) active() *roblox.Client {
	r.mu.RLock()
	defer r.mu.RUnlock()
	return r.clients[r.activeID]
}

func (r *accountRegistry) refreshAudioQuota(userID int64) error {
	r.mu.RLock()
	c, exists := r.clients[userID]
	r.mu.RUnlock()
	if !exists {
		return errUnknownAccount
	}
	r.audioQuotas.refresh(c)
	return nil
}

func (r *accountRegistry) list() []accountSummary {
	r.mu.RLock()
	defer r.mu.RUnlock()
	summaries := make([]accountSummary, 0, len(r.clients))
	for id, c := range r.clients {
		var audioQuota *audioQuotaStatus
		if status, exists := r.audioQuotas.status(id); exists {
			audioQuota = &status
		}
		summaries = append(summaries, accountSummary{
			UserID:      id,
			Username:    c.UserInfo.Username,
			DisplayName: c.UserInfo.DisplayName,
			HasAPIKey:   c.APIKey != "",
			IsActive:    id == r.activeID,
			AudioQuota:  audioQuota,
		})
	}
	sort.Slice(summaries, func(i, j int) bool { return summaries[i].UserID < summaries[j].UserID })
	return summaries
}
