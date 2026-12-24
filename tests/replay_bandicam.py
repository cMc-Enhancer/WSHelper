import csv, subprocess as sp, sys, tempfile
from pathlib import Path
base=Path(__file__).resolve().parent
local_lib=base.parent/'.replay'/'lib'
if local_lib.is_dir():
    sys.path.insert(0,str(local_lib))
import cv2, imageio_ffmpeg, numpy as np

# Calibrated for the 2264 x 1372 recording: game bounds (230,220,2022,1138).
# Only undo player geometry. Pass all 192 columns in color to the production filter.
grid=np.meshgrid((np.arange(192,dtype=np.float32)+3.5)*2022/1280-1.5,
                 (np.arange(104,dtype=np.float32)+547.5)*1138/720-.5-856)

def replay(clip,folder,debuff='all'):
    folder.mkdir(parents=True,exist_ok=True)
    cap=cv2.VideoCapture(str(clip))
    if not cap.isOpened() or (int(cap.get(3)),int(cap.get(4)),round(cap.get(5)))!=(2264,1372,60):
        raise ValueError("Expected 2264x1372, 60 fps, matching this recording's player bounds")
    crops=[]
    try:
        while True:
            ok,frame=cap.read()
            if not ok: break
            crops.append(frame[1076:1256,230:550].copy())
    finally:
        cap.release()
    if not crops:raise ValueError('No frames decoded')
    with tempfile.TemporaryDirectory(dir=folder) as tmp:
        area=Path(tmp)
        def scan(label,phase=0,render=False):
            args=[str(base.parent/'.replay'/'ChatReplay.exe'),str(area),'60',debuff]
            if render: args.append('render')
            with sp.Popen(args,stdin=sp.PIPE) as process:
                buf=np.zeros((104,192,4),np.uint8)
                for n in range(phase,len(crops)):
                    if (n-phase)%21==0:
                        buf[:,:,:3]=cv2.remap(crops[n],*grid,cv2.INTER_LANCZOS4)
                    process.stdin.write(buf.tobytes())
                process.stdin.close()
                if process.wait():raise RuntimeError('Reader failed')
            log=area/'rows.csv'
            log.replace(folder/(label+'.csv'))
            with (folder/(label+'.csv')).open(encoding='utf-8-sig') as fd:
                print(label,[(int(r['frame'])+phase,r['new']) for r in csv.DictReader(fd) if r['new']])
        for p in range(1,21):
            scan('offset-%02d'%p,phase=p)
        scan('production',render=True)
        sp.run([imageio_ffmpeg.get_ffmpeg_exe(),'-loglevel','error','-y','-i',str(clip),
            '-framerate','60','-i',str(area/'%05d.png'),'-filter_complex',
            '[0:v]crop=2022:1138:230:220,scale=1920:1080:flags=lanczos,setsar=1,setpts=N/(60*TB)[g];[g][1:v]overlay=8:682:shortest=1:format=auto,format=yuv420p[ok]',
            '-map','[ok]','-an','-r','60','-c:v','libx264','-preset','veryfast','-crf','16',
            '-threads','8','-map_metadata','-1','-movflags','+faststart',str(folder/'replay.mp4')],check=True)

if __name__=='__main__':
    replay(Path(sys.argv[1]),Path(sys.argv[2]),sys.argv[3] if len(sys.argv)>3 else 'all')
