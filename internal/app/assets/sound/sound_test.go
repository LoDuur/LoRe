package sound

import "testing"

func TestNewPermissionRequest(t *testing.T) {
	tests := []struct {
		name        string
		universeID  int64
		userIDs     []int64
		subjectIDs  []string
		subjectType string
	}{
		{
			name:        "uses selected users",
			universeID:  123,
			userIDs:     []int64{456, 789},
			subjectType: "User",
			subjectIDs:  []string{"456", "789"},
		},
		{
			name:        "defaults to current universe",
			universeID:  123,
			subjectType: "Universe",
			subjectIDs:  []string{"123"},
		},
	}

	for _, tt := range tests {
		t.Run(tt.name, func(t *testing.T) {
			request := newPermissionRequest(tt.universeID, tt.userIDs)
			if len(request.Requests) != len(tt.subjectIDs) {
				t.Fatalf("got %d permission requests, want %d", len(request.Requests), len(tt.subjectIDs))
			}

			for i, permission := range request.Requests {
				if permission.SubjectType != tt.subjectType {
					t.Errorf("subject type = %q, want %q", permission.SubjectType, tt.subjectType)
				}
				if permission.SubjectID != tt.subjectIDs[i] {
					t.Errorf("subject ID = %q, want %q", permission.SubjectID, tt.subjectIDs[i])
				}
				if permission.Action != "Use" {
					t.Errorf("action = %q, want %q", permission.Action, "Use")
				}
			}
		})
	}
}
