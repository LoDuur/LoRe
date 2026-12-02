package main

import (
	"encoding/json"
	"fmt"
	"log"
	"net"
	"net/http"
	"time"

	"github.com/LoDuur/LoSpoof/internal/app/assets"
	"github.com/LoDuur/LoSpoof/internal/app/request"
	"github.com/LoDuur/LoSpoof/internal/app/response"
	"github.com/LoDuur/LoSpoof/internal/color"
	"github.com/LoDuur/LoSpoof/internal/files"
	"github.com/LoDuur/LoSpoof/internal/updater"
)

var CompatiblePluginVersion = ""

func getOutputFileName(reuploadType string) string {
	t := time.Now()
	return fmt.Sprintf("Output_%s_%s.json", reuploadType, t.Format("2006-01-02_15-04-05"))
}

func serve(accounts *accountRegistry, controlToken string) error {
	mux := http.NewServeMux()
	var exportedJSONName string
	var exportJSON bool
	var busy bool
	finished := true

	respHistory := make([]response.ResponseItem, 0)
	resp := response.New(func(i response.ResponseItem) {
		if exportJSON {
			respHistory = append(respHistory, i)

			j, err := json.Marshal(respHistory)
			if err != nil {
				log.Fatal(err)
			}

			if err := files.Write(exportedJSONName, string(j)); err != nil {
				log.Fatal(err)
			}
		}
	})

	mux.HandleFunc("GET /", func(w http.ResponseWriter, r *http.Request) {
		w.WriteHeader(http.StatusOK)
		if resp.Len() == 0 && !busy {
			if !finished {
				finished = true
				busy = false
				exportJSON = false

				resp.Clear()
				respHistory = make([]response.ResponseItem, 0)

				fmt.Fprint(w, "done")
				fmt.Println("Finished reuploading. (you can rerun without restarting)")
			}

			return
		}

		if err := resp.EncodeJSON(json.NewEncoder(w)); err != nil {
			log.Fatal(err)
		} else {
			resp.Clear()
		}
	})

	mux.HandleFunc("POST /reupload", func(w http.ResponseWriter, r *http.Request) {
		if busy || !finished {
			w.WriteHeader(http.StatusServiceUnavailable)
			return
		}

		var req request.RawRequest
		if err := json.NewDecoder(r.Body).Decode(&req); err != nil {
			color.Error.Println(err)
			w.WriteHeader(http.StatusInternalServerError)
			return
		}

		if CompatiblePluginVersion != "" && req.PluginVersion != CompatiblePluginVersion {
			w.WriteHeader(http.StatusConflict)
			return
		}

		c := accounts.active()
		if c == nil {
			w.WriteHeader(http.StatusPreconditionFailed)
			return
		}

		if exists := assets.DoesModuleExist(req.AssetType); !exists {
			w.WriteHeader(http.StatusNotFound)
			return
		}

		isAudio := req.AssetType == "Sound"
		if isAudio {
			switch err := checkAudioQuota(accounts.audioQuotas.lastKnown(c.UserInfo.ID), len(req.IDs)); err {
			case nil:
			case errAudioQuotaUnknown:
				color.Warn.Println(err)
			default:
				color.Error.Println(err)
				w.WriteHeader(http.StatusTooManyRequests)
				return
			}
		}

		startReupload, err := assets.NewReuploadHandlerWithType(req.AssetType, c, &req, resp)
		if err != nil {
			color.Error.Println(err)
			w.WriteHeader(http.StatusInternalServerError)
			return
		}

		if exportJSON = req.ExportJSON; exportJSON {
			exportedJSONName = getOutputFileName(req.AssetType)
		}

		busy = true
		finished = false

		go func() {
			start := time.Now()
			err := startReupload()
			busy = false
			if err != nil {
				finished = true
				color.Error.Println("Failed to start reuploading: ", err)
				return
			}

			if isAudio {
				accounts.audioQuotas.refresh(c)
			}

			duration := time.Since(start)
			fmt.Printf("Reuploading took %d hours, %d minutes, and %d seconds\n", int(duration.Hours()), int(duration.Minutes())%60, int(duration.Seconds())%60)
			fmt.Println("Waiting for client to finish changing ids...")
		}()

		w.WriteHeader(http.StatusOK)
	})

	registerPluginRoutes(mux, updater.NewChecker())

	if controlToken != "" {
		registerControlRoutes(mux, controlToken, accounts, func() bool { return busy || !finished })
	}

	address := "127.0.0.1:" + port
	if isPortInUse(address) {
		return fmt.Errorf("port %s is already used by another program. Close it (for example an old Asset Reuploader) and try again", port)
	}
	return http.ListenAndServe(address, mux)
}

func isPortInUse(address string) bool {
	conn, err := net.DialTimeout("tcp", address, 300*time.Millisecond)
	if err != nil {
		return false
	}
	conn.Close()
	return true
}
