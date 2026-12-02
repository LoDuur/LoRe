package main

import (
	"net/http"

	"github.com/LoDuur/LoSpoof/internal/updater"
)

type pluginLatestResponse struct {
	Latest          string `json:"latest"`
	UpdateAvailable bool   `json:"updateAvailable"`
}

type pluginUpdateResponse struct {
	Installed string `json:"installed"`
}

func registerPluginRoutes(mux *http.ServeMux, checker *updater.Checker) {
	mux.HandleFunc("GET /plugin/latest", func(w http.ResponseWriter, r *http.Request) {
		release, err := checker.LatestRelease(r.Context())
		if err != nil {
			writeError(w, http.StatusBadGateway, err)
			return
		}
		current := r.URL.Query().Get("current")
		writeJSON(w, http.StatusOK, pluginLatestResponse{
			Latest:          release.Version,
			UpdateAvailable: updater.IsNewer(release.Version, current),
		})
	})

	mux.HandleFunc("POST /plugin/update", func(w http.ResponseWriter, r *http.Request) {
		installed, err := checker.InstallLatestPlugin(r.Context())
		if err != nil {
			writeError(w, http.StatusBadGateway, err)
			return
		}
		writeJSON(w, http.StatusOK, pluginUpdateResponse{Installed: installed})
	})
}
