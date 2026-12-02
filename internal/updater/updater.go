package updater

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"net/http"
	"os"
	"path/filepath"
	"runtime"
	"strconv"
	"strings"
	"sync"
	"time"
)

const (
	releaseURL      = "https://api.github.com/repos/LoDuur/LoRe/releases/latest"
	pluginAssetName = "LoSpoof.rbxm"
	maxPluginBytes  = 20 << 20
	releaseCacheTTL = 10 * time.Minute
)

var ErrPluginAssetMissing = errors.New("latest release has no " + pluginAssetName)

type Release struct {
	Version        string
	PluginAssetURL string
}

type githubRelease struct {
	TagName string `json:"tag_name"`
	Assets  []struct {
		Name               string `json:"name"`
		BrowserDownloadURL string `json:"browser_download_url"`
	} `json:"assets"`
}

type Checker struct {
	httpClient *http.Client

	mu          sync.Mutex
	cached      *Release
	lastFetched time.Time
}

func NewChecker() *Checker {
	return &Checker{httpClient: &http.Client{Timeout: 30 * time.Second}}
}

func (c *Checker) LatestRelease(ctx context.Context) (*Release, error) {
	c.mu.Lock()
	defer c.mu.Unlock()
	if c.cached != nil && time.Since(c.lastFetched) < releaseCacheTTL {
		return c.cached, nil
	}

	req, err := http.NewRequestWithContext(ctx, "GET", releaseURL, http.NoBody)
	if err != nil {
		return nil, err
	}
	req.Header.Set("Accept", "application/vnd.github+json")

	resp, err := c.httpClient.Do(req)
	if err != nil {
		return nil, err
	}
	defer resp.Body.Close()
	if resp.StatusCode != http.StatusOK {
		return nil, fmt.Errorf("github releases: %s", resp.Status)
	}

	var body githubRelease
	if err := json.NewDecoder(resp.Body).Decode(&body); err != nil {
		return nil, err
	}

	release := &Release{Version: strings.TrimPrefix(body.TagName, "v")}
	for _, asset := range body.Assets {
		if asset.Name == pluginAssetName {
			release.PluginAssetURL = asset.BrowserDownloadURL
		}
	}

	c.cached = release
	c.lastFetched = time.Now()
	return release, nil
}

func (c *Checker) InstallLatestPlugin(ctx context.Context) (string, error) {
	release, err := c.LatestRelease(ctx)
	if err != nil {
		return "", err
	}
	if release.PluginAssetURL == "" {
		return "", ErrPluginAssetMissing
	}

	req, err := http.NewRequestWithContext(ctx, "GET", release.PluginAssetURL, http.NoBody)
	if err != nil {
		return "", err
	}
	resp, err := c.httpClient.Do(req)
	if err != nil {
		return "", err
	}
	defer resp.Body.Close()
	if resp.StatusCode != http.StatusOK {
		return "", fmt.Errorf("download plugin: %s", resp.Status)
	}

	data, err := io.ReadAll(io.LimitReader(resp.Body, maxPluginBytes+1))
	if err != nil {
		return "", err
	}
	if len(data) > maxPluginBytes {
		return "", errors.New("plugin download is larger than expected")
	}

	dir, err := PluginsDir()
	if err != nil {
		return "", err
	}
	if err := writeFileAtomic(filepath.Join(dir, pluginAssetName), data); err != nil {
		return "", err
	}
	return release.Version, nil
}

func PluginsDir() (string, error) {
	switch runtime.GOOS {
	case "darwin":
		home, err := os.UserHomeDir()
		if err != nil {
			return "", err
		}
		return filepath.Join(home, "Documents", "Roblox", "Plugins"), nil
	case "windows":
		localAppData := os.Getenv("LOCALAPPDATA")
		if localAppData == "" {
			return "", errors.New("LOCALAPPDATA is not set")
		}
		return filepath.Join(localAppData, "Roblox", "Plugins"), nil
	default:
		return "", fmt.Errorf("roblox studio is not supported on %s", runtime.GOOS)
	}
}

func writeFileAtomic(path string, data []byte) error {
	if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
		return err
	}
	tmp, err := os.CreateTemp(filepath.Dir(path), ".lospoof-*")
	if err != nil {
		return err
	}
	tmpPath := tmp.Name()
	defer os.Remove(tmpPath)

	if _, err := tmp.Write(data); err != nil {
		tmp.Close()
		return err
	}
	if err := tmp.Close(); err != nil {
		return err
	}
	return os.Rename(tmpPath, path)
}

func IsNewer(latest, current string) bool {
	latestParts, okLatest := parseVersion(latest)
	currentParts, okCurrent := parseVersion(current)
	if !okLatest || !okCurrent {
		return false
	}
	for i := range latestParts {
		if latestParts[i] != currentParts[i] {
			return latestParts[i] > currentParts[i]
		}
	}
	return false
}

func parseVersion(version string) ([3]int, bool) {
	var parts [3]int
	fields := strings.Split(strings.TrimPrefix(strings.TrimSpace(version), "v"), ".")
	if len(fields) == 0 || len(fields) > 3 {
		return parts, false
	}
	for i, field := range fields {
		n, err := strconv.Atoi(field)
		if err != nil || n < 0 {
			return parts, false
		}
		parts[i] = n
	}
	return parts, true
}
