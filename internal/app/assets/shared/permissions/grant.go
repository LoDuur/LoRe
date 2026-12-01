package permissions

import (
	"fmt"
	"net"
	"time"

	"github.com/kartFr/Asset-Reuploader/internal/app/context"
	"github.com/kartFr/Asset-Reuploader/internal/color"
	"github.com/kartFr/Asset-Reuploader/internal/retry"
	"github.com/kartFr/Asset-Reuploader/internal/roblox/assets"
	"github.com/kartFr/Asset-Reuploader/internal/roblox/develop"
	"github.com/kartFr/Asset-Reuploader/internal/taskqueue"
)

func NewGranter(ctx *context.Context, body assets.PermissionRequest) func(assetInfo *develop.AssetInfo, newID int64) {
	client := ctx.Client
	logger := ctx.Logger
	pauseController := ctx.PauseController
	permissionQueue := taskqueue.New[*assets.PermissionResponse](time.Minute, 60)

	grant := func(newID int64) error {
		permissionHandler, err := assets.NewUpdatePermissionsHandler(client, newID, body)
		if err != nil {
			return err
		}

		res := <-permissionQueue.QueueTask(func() (*assets.PermissionResponse, error) {
			return retry.Do(
				retry.NewOptions(retry.Tries(3)),
				func(try int) (*assets.PermissionResponse, error) {
					pauseController.WaitIfPaused()
					if try > 1 {
						permissionQueue.Limiter.Wait()
					}

					permissionResponse, err := permissionHandler()
					if err == nil {
						return permissionResponse, nil
					}

					if err == assets.UpdatePermissionErrors.ErrNotAuthenticated {
						return nil, &retry.ExitRetry{Err: err}
					}
					switch err.(type) {
					case *net.OpError, *net.DNSError:
						permissionQueue.Limiter.Decrement()
					}

					return nil, &retry.ContinueRetry{Err: err}
				},
			)
		})
		return res.Error
	}

	return func(assetInfo *develop.AssetInfo, newID int64) {
		if err := grant(newID); err != nil {
			message := fmt.Sprintf(">> %s(%d) failed to grant permission: ", assetInfo.Name, newID) + err.Error()
			if pauseController.IsPaused {
				color.Error.Fprintln(logger.History, message)
			} else {
				logger.Error(message)
			}
			return
		}

		message := fmt.Sprintf(">> %s(%d) granted permission", assetInfo.Name, newID)
		if pauseController.IsPaused {
			color.Info.Fprintln(logger.History, message)
		} else {
			logger.Info(message)
		}
	}
}
