"""Convert extracted numeric DDS icon files to PNG without changing their artwork."""
import argparse
from pathlib import Path
from PIL import Image

if __name__ == '__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('source');parser.add_argument('destination')
    args=parser.parse_args();source=Path(args.source);target=Path(args.destination)
    target.mkdir(parents=True,exist_ok=False)
    count=0
    for path in source.glob('*.dds'):
        if not path.stem.isascii() or not path.stem.isdigit():raise ValueError('Icon filenames must be numeric IDs')
        with Image.open(path) as image:image.convert('RGBA').save(target/(path.stem+'.png'),optimize=True)
        count+=1
    print(f'Converted {count} native item icons.')
