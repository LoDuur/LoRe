package main

import (
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"

	"github.com/LoDuur/LoSpoof/internal/roblox"
)

func newTestClient(userID int64) *roblox.Client {
	return &roblox.Client{UserInfo: roblox.UserInfo{ID: userID}}
}

func TestAccountRegistryActiveSelection(t *testing.T) {
	accounts := newAccountRegistry()
	if accounts.active() != nil {
		t.Fatal("empty registry should have no active account")
	}

	accounts.add(newTestClient(1))
	accounts.add(newTestClient(2))
	if got := accounts.active().UserInfo.ID; got != 1 {
		t.Fatalf("first added account should be active, got %d", got)
	}

	if err := accounts.setActive(2); err != nil {
		t.Fatal(err)
	}
	if err := accounts.setActive(99); err != errUnknownAccount {
		t.Fatalf("expected errUnknownAccount, got %v", err)
	}

	if err := accounts.remove(2); err != nil {
		t.Fatal(err)
	}
	if accounts.active() != nil {
		t.Fatal("removing the active account should leave none active")
	}
	if len(accounts.list()) != 1 {
		t.Fatalf("expected 1 account, got %d", len(accounts.list()))
	}
}

func TestControlRoutesRequireToken(t *testing.T) {
	mux := http.NewServeMux()
	accounts := newAccountRegistry()
	accounts.add(newTestClient(7))
	registerControlRoutes(mux, "secret", accounts, func() bool { return false })

	cases := []struct {
		name       string
		token      string
		wantStatus int
	}{
		{"missing token", "", http.StatusUnauthorized},
		{"wrong token", "nope", http.StatusUnauthorized},
		{"valid token", "secret", http.StatusOK},
	}
	for _, tc := range cases {
		req := httptest.NewRequest("GET", "/control/status", nil)
		if tc.token != "" {
			req.Header.Set(controlTokenHeader, tc.token)
		}
		rec := httptest.NewRecorder()
		mux.ServeHTTP(rec, req)
		if rec.Code != tc.wantStatus {
			t.Errorf("%s: got %d, want %d", tc.name, rec.Code, tc.wantStatus)
		}
	}

	req := httptest.NewRequest("POST", "/control/active", strings.NewReader(`{"userId":404}`))
	req.Header.Set(controlTokenHeader, "secret")
	rec := httptest.NewRecorder()
	mux.ServeHTTP(rec, req)
	if rec.Code != http.StatusNotFound {
		t.Errorf("unknown account: got %d, want 404", rec.Code)
	}

	req = httptest.NewRequest("POST", "/control/accounts", strings.NewReader(`{"cookie":"  "}`))
	req.Header.Set(controlTokenHeader, "secret")
	rec = httptest.NewRecorder()
	mux.ServeHTTP(rec, req)
	if rec.Code != http.StatusBadRequest {
		t.Errorf("blank cookie: got %d, want 400", rec.Code)
	}
}
