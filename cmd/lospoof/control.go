package main

import (
	"crypto/subtle"
	"encoding/json"
	"errors"
	"net/http"
	"strconv"
	"strings"

	"github.com/LoDuur/LoSpoof/internal/roblox"
)

const (
	controlTokenHeader  = "X-LoSpoof-Token"
	maxControlBodyBytes = 16 << 10
)

var Version = "dev"

type addAccountBody struct {
	Cookie string `json:"cookie"`
	APIKey string `json:"apiKey"`
}

type setActiveBody struct {
	UserID int64 `json:"userId"`
}

type statusResponse struct {
	Version  string           `json:"version"`
	IsBusy   bool             `json:"isBusy"`
	Accounts []accountSummary `json:"accounts"`
}

func requireControlToken(token string, next http.HandlerFunc) http.HandlerFunc {
	return func(w http.ResponseWriter, r *http.Request) {
		provided := r.Header.Get(controlTokenHeader)
		if subtle.ConstantTimeCompare([]byte(provided), []byte(token)) != 1 {
			w.WriteHeader(http.StatusUnauthorized)
			return
		}
		r.Body = http.MaxBytesReader(w, r.Body, maxControlBodyBytes)
		next(w, r)
	}
}

func writeJSON(w http.ResponseWriter, status int, value any) {
	w.Header().Set("Content-Type", "application/json")
	w.WriteHeader(status)
	_ = json.NewEncoder(w).Encode(value)
}

func writeError(w http.ResponseWriter, status int, err error) {
	writeJSON(w, status, map[string]string{"error": err.Error()})
}

func registerControlRoutes(mux *http.ServeMux, token string, accounts *accountRegistry, isBusy func() bool) {
	mux.HandleFunc("GET /control/status", requireControlToken(token, func(w http.ResponseWriter, r *http.Request) {
		writeJSON(w, http.StatusOK, statusResponse{Version: Version, IsBusy: isBusy(), Accounts: accounts.list()})
	}))

	mux.HandleFunc("POST /control/accounts", requireControlToken(token, func(w http.ResponseWriter, r *http.Request) {
		var body addAccountBody
		if err := json.NewDecoder(r.Body).Decode(&body); err != nil {
			writeError(w, http.StatusBadRequest, err)
			return
		}
		cookie := strings.TrimSpace(body.Cookie)
		if cookie == "" {
			writeError(w, http.StatusBadRequest, errors.New("cookie is required"))
			return
		}

		c, err := roblox.NewClient(cookie)
		if err != nil {
			writeError(w, http.StatusUnprocessableEntity, err)
			return
		}
		c.APIKey = strings.TrimSpace(body.APIKey)
		accounts.add(c)
		_ = accounts.refreshAudioQuota(c.UserInfo.ID)
		writeJSON(w, http.StatusOK, accountSummary{
			UserID:      c.UserInfo.ID,
			Username:    c.UserInfo.Username,
			DisplayName: c.UserInfo.DisplayName,
			HasAPIKey:   c.APIKey != "",
		})
	}))

	mux.HandleFunc("DELETE /control/accounts/{userId}", requireControlToken(token, func(w http.ResponseWriter, r *http.Request) {
		userID, err := strconv.ParseInt(r.PathValue("userId"), 10, 64)
		if err != nil {
			writeError(w, http.StatusBadRequest, err)
			return
		}
		if err := accounts.remove(userID); err != nil {
			writeError(w, http.StatusNotFound, err)
			return
		}
		writeJSON(w, http.StatusOK, accounts.list())
	}))

	mux.HandleFunc("POST /control/active", requireControlToken(token, func(w http.ResponseWriter, r *http.Request) {
		var body setActiveBody
		if err := json.NewDecoder(r.Body).Decode(&body); err != nil {
			writeError(w, http.StatusBadRequest, err)
			return
		}
		if err := accounts.setActive(body.UserID); err != nil {
			writeError(w, http.StatusNotFound, err)
			return
		}
		_ = accounts.refreshAudioQuota(body.UserID)
		writeJSON(w, http.StatusOK, accounts.list())
	}))

	mux.HandleFunc("POST /control/accounts/{userId}/audio-quota", requireControlToken(token, func(w http.ResponseWriter, r *http.Request) {
		userID, err := strconv.ParseInt(r.PathValue("userId"), 10, 64)
		if err != nil {
			writeError(w, http.StatusBadRequest, err)
			return
		}
		if err := accounts.refreshAudioQuota(userID); err != nil {
			writeError(w, http.StatusNotFound, err)
			return
		}
		writeJSON(w, http.StatusOK, accounts.list())
	}))
}
