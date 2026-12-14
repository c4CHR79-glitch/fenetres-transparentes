package main

import (
	"image"
	"image/color"
	"image/png"
	"os"
	"path/filepath"
)

func main() {
	output := filepath.Join("packaging", "msix", "Assets")
	if err := os.MkdirAll(output, 0o755); err != nil {
		panic(err)
	}
	for _, size := range []int{44, 50, 150} {
		if err := saveLogo(filepath.Join(output, logoName(size)), size); err != nil {
			panic(err)
		}
	}
}

func logoName(size int) string {
	switch size {
	case 44:
		return "Square44x44Logo.png"
	case 50:
		return "StoreLogo.png"
	default:
		return "Square150x150Logo.png"
	}
}

func saveLogo(path string, size int) error {
	img := image.NewNRGBA(image.Rect(0, 0, size, size))
	for y := 0; y < size; y++ {
		for x := 0; x < size; x++ {
			img.SetNRGBA(x, y, color.NRGBA{R: 8, G: 13, B: 27, A: 255})
		}
	}

	// Draw a compact cyan N and a violet highlight, using normalized coordinates.
	polygon(img, size, [][2]float64{{0.25, 0.72}, {0.25, 0.28}, {0.37, 0.28}, {0.64, 0.59}, {0.64, 0.28}, {0.76, 0.28}, {0.76, 0.72}, {0.64, 0.72}, {0.37, 0.41}, {0.37, 0.72}}, color.NRGBA{R: 72, G: 230, B: 246, A: 255})
	polygon(img, size, [][2]float64{{0.64, 0.17}, {0.77, 0.17}, {0.77, 0.23}, {0.64, 0.23}}, color.NRGBA{R: 165, G: 112, B: 255, A: 255})

	file, err := os.Create(path)
	if err != nil {
		return err
	}
	defer file.Close()
	return png.Encode(file, img)
}

func polygon(img *image.NRGBA, size int, points [][2]float64, fill color.NRGBA) {
	for y := 0; y < size; y++ {
		for x := 0; x < size; x++ {
			px := (float64(x) + 0.5) / float64(size)
			py := (float64(y) + 0.5) / float64(size)
			if inside(px, py, points) {
				img.SetNRGBA(x, y, fill)
			}
		}
	}
}

func inside(x, y float64, points [][2]float64) bool {
	result := false
	for i, j := 0, len(points)-1; i < len(points); j, i = i, i+1 {
		xi, yi := points[i][0], points[i][1]
		xj, yj := points[j][0], points[j][1]
		if (yi > y) != (yj > y) && x < (xj-xi)*(y-yi)/(yj-yi)+xi {
			result = !result
		}
	}
	return result
}
