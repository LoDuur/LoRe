package assetutils

import (
	"strconv"

	"github.com/kartFr/Asset-Reuploader/internal/roblox/assets"
)

func NewPermissionBody(subjectType string, subjectIDs []int64) assets.PermissionRequest {
	requests := make([]assets.PermissionRequestItem, len(subjectIDs))

	for i, subjectID := range subjectIDs {
		requests[i] = assets.PermissionRequestItem{
			SubjectType: subjectType,
			SubjectID:   strconv.FormatInt(subjectID, 10),
			Action:      "Use",
		}
	}

	return assets.PermissionRequest{
		Requests: requests,
	}
}
