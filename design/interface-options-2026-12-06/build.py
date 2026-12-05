"""Build the offline concept gallery; bundle captures if they already exist."""
import base64
from pathlib import Path
import zipfile

here = Path(__file__).resolve().parent
repo = here.parents[1]
output = repo / 'outputs' / 'Dikri-design-options-2026-12-06'
output.mkdir(parents=True, exist_ok=True)
font_dir = repo / 'src' / 'Dikri' / 'ui' / 'fonts' / 'medeo'
css = (here / 'gallery.css').read_text(encoding='utf-8')
encoded = base64.b64encode((font_dir / 'MedeoSansVariable.woff2').read_bytes()).decode('ascii')
css = css.replace("url('../../src/Dikri/ui/fonts/medeo/MedeoSansVariable.woff2')", f"url('data:font/woff2;base64,{encoded}')")
script = (here / 'gallery.js').read_text(encoding='utf-8')
html = (here / 'index.html').read_text(encoding='utf-8')
html = html.replace('<link rel="stylesheet" href="gallery.css">', '<style>\n' + css + '\n</style>')
html = html.replace('<script src="gallery.js"></script>', '<script>\n' + script.replace('</script', '<\\/script') + '\n</script>')
license_text = (font_dir / 'OFL.txt').read_text(encoding='utf-8-sig')
html = html.replace('</body>', '<script type="text/plain" id="medeo-font-license">\n' + license_text + '\n</script>\n</body>')
(output / 'Dikri-20-designs.html').write_text(html, encoding='utf-8')
(output / 'Medeo-OFL.txt').write_bytes((font_dir / 'OFL.txt').read_bytes())
archive = output / 'Dikri-20-designs.zip'
with zipfile.ZipFile(archive, 'w', compression=zipfile.ZIP_DEFLATED) as bundle:
    for path in sorted(output.iterdir()):
        if path.suffix.lower() in {'.html', '.png', '.txt'}:
            bundle.write(path, path.name)
print('Offline gallery ready; PNG captures in bundle: ' + str(len(list(output.glob('*.png')))))
