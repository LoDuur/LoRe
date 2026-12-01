package request

import "testing"

func TestFromRawRequestRejectsNonPositivePermissionUserIDs(t *testing.T) {
	for _, userIDs := range [][]int64{{-1}, {0}, {123, -5}} {
		_, err := FromRawRequest(nil, &RawRequest{PermissionUserIDs: userIDs})
		if err == nil {
			t.Fatalf("expected an error for permission user IDs %v", userIDs)
		}
	}
}
