package assets

import (
	"errors"
	"fmt"

	"github.com/LoDuur/LoSpoof/internal/app/assets/animation"
	"github.com/LoDuur/LoSpoof/internal/app/assets/mesh"
	"github.com/LoDuur/LoSpoof/internal/app/assets/shared/clientutils"
	"github.com/LoDuur/LoSpoof/internal/app/assets/shared/permissions"
	"github.com/LoDuur/LoSpoof/internal/app/assets/sound"
	"github.com/LoDuur/LoSpoof/internal/app/context"
	"github.com/LoDuur/LoSpoof/internal/app/request"
	"github.com/LoDuur/LoSpoof/internal/app/response"
	"github.com/LoDuur/LoSpoof/internal/console"
	"github.com/LoDuur/LoSpoof/internal/roblox"
)

var assetModules = map[string]func(ctx *context.Context, r *request.Request){
	"Animation": animation.Reupload,
	"Mesh":      mesh.Reupload,
	"Sound":     sound.Reupload,
}

func NewReuploadHandlerWithType(assetType string, c *roblox.Client, r *request.RawRequest, resp *response.Response) (func() error, error) {
	reupload, exists := assetModules[assetType]
	if !exists {
		return func() error { return nil }, errors.New(assetType + " module does not exist")
	}

	return func() error {
		ctx := context.New(c, resp)

		console.ClearScreen()

		fmt.Println("Getting current place details...")
		req, err := request.FromRawRequest(c, r)
		console.ClearScreen()
		if err != nil {
			return err
		}

		fmt.Println("Checking if account can edit universe...")
		err = permissions.CanEditUniverse(ctx, req)
		console.ClearScreen()
		if err != nil {
			clientutils.GetNewCookie(ctx, req, err.Error())
		}

		reupload(ctx, req)
		return nil
	}, nil
}

func DoesModuleExist(m string) bool {
	_, exists := assetModules[m]
	return exists
}
