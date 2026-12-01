package request

import (
	"errors"

	"github.com/kartFr/Asset-Reuploader/internal/roblox"
	"github.com/kartFr/Asset-Reuploader/internal/roblox/games"
)

type RawRequest struct {
	PlaceID           int64   `json:"placeId"`
	CreatorID         int64   `json:"creatorId"`
	IDs               []int64 `json:"ids"`
	DefaultPlaceIDs   []int64 `json:"defaultPlaceIds"`
	PluginVersion     string  `json:"pluginVersion"`
	AssetType         string  `json:"assetType"`
	ExportJSON        bool    `json:"exportJSON"`
	IsGroup           bool    `json:"isGroup"`
	PermissionUserIDs []int64 `json:"permissionUserIds"`
}

type Request struct {
	UniverseID        int64
	PlaceID           int64
	CreatorID         int64
	IDs               []int64
	DefaultPlaceIDs   []int64
	IsGroup           bool
	PermissionUserIDs []int64
}

func FromRawRequest(c *roblox.Client, req *RawRequest) (*Request, error) {
	for _, userID := range req.PermissionUserIDs {
		if userID <= 0 {
			return nil, errors.New("permission user IDs must be positive")
		}
	}

	placeID := req.PlaceID

	placesInfo, err := games.MultiGetPlaceDetails(c, []int64{placeID})
	if err != nil {
		return nil, err
	}

	return &Request{
		UniverseID:        placesInfo[0].UniverseID,
		PlaceID:           placeID,
		CreatorID:         req.CreatorID,
		IDs:               req.IDs,
		DefaultPlaceIDs:   req.DefaultPlaceIDs,
		IsGroup:           req.IsGroup,
		PermissionUserIDs: req.PermissionUserIDs,
	}, nil
}
