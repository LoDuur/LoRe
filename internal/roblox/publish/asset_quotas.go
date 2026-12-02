package publish

import (
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"net/http"
	"time"

	"github.com/LoDuur/LoSpoof/internal/roblox"
)

const audioQuotaURL = "https://publish.roblox.com/v1/asset-quotas?resourceType=RateLimitUpload&assetType=Audio"

var ErrQuotaUnauthorized = errors.New("re-login needed")

type AssetQuota struct {
	Usage          int
	Capacity       int
	ExpirationTime *time.Time
}

type assetQuotasResponse struct {
	Quotas []struct {
		Duration       string `json:"duration"`
		Usage          int    `json:"usage"`
		Capacity       int    `json:"capacity"`
		ExpirationTime string `json:"expirationTime"`
	} `json:"quotas"`
}

func AudioQuota(c *roblox.Client) (*AssetQuota, error) {
	req, err := http.NewRequest("GET", audioQuotaURL, http.NoBody)
	if err != nil {
		return nil, err
	}
	req.AddCookie(&http.Cookie{Name: ".ROBLOSECURITY", Value: c.Cookie})

	resp, err := c.DoRequest(req)
	if err != nil {
		return nil, err
	}
	defer resp.Body.Close()

	body, err := io.ReadAll(io.LimitReader(resp.Body, 64<<10))
	if err != nil {
		return nil, err
	}

	switch resp.StatusCode {
	case http.StatusOK:
		return parseAudioQuota(body)
	case http.StatusUnauthorized, http.StatusForbidden:
		return nil, ErrQuotaUnauthorized
	default:
		return nil, fmt.Errorf("%s: %s", resp.Status, body)
	}
}

func parseAudioQuota(body []byte) (*AssetQuota, error) {
	var parsed assetQuotasResponse
	if err := json.Unmarshal(body, &parsed); err != nil {
		return nil, fmt.Errorf("unexpected asset-quotas response %q: %w", body, err)
	}
	if len(parsed.Quotas) == 0 {
		return nil, fmt.Errorf("asset-quotas response has no quotas: %s", body)
	}

	quota := parsed.Quotas[0]
	result := &AssetQuota{Usage: quota.Usage, Capacity: quota.Capacity}
	if expiration, err := time.Parse(time.RFC3339Nano, quota.ExpirationTime); err == nil {
		result.ExpirationTime = &expiration
	}
	return result, nil
}
