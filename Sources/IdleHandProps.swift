import AppKit

// Drawn accent marks that sit alongside the lit accessories.
extension IdleStage {
    private func place(_ origin:CGPoint,angle:CGFloat=0,opacity:CGFloat,draw:()->Void) {
        guard opacity>0 else {return}
        context.saveGState();defer {context.restoreGState()}
        context.setAlpha(opacity);context.translateBy(x:origin.x,y:origin.y);context.rotate(by:angle)
        draw()
    }

    func punchTrails(far:Bool) {
        let alpha=hold(0,8,178,193),grip=far ? 1:0,pad=socket(grip)
        let punch=far ? hold(40,44,47,49):hold(22,25,27,29)+hold(87,91,94,96)
        let past=socket(grip,at:max(0,frame-3)),dx=past.x-pad.x,dy=past.y-pad.y,d=hypot(dx,dy)
        if punch>0.15 && dx < -3 && d>5 {
            let ux=dx/d,uy=dy/d,length=min(10,d*0.56)
            for offset:CGFloat in [-3,2.4] {
                let a=CGPoint(x:pad.x+ux*7-uy*offset,y:pad.y+uy*7+ux*offset)
                let b=CGPoint(x:a.x+ux*length,y:a.y+uy*length)
                let trail=NSBezierPath();trail.move(to:a);trail.line(to:b)
                stroke(trail,0xa46e61,1.0,alpha*0.77)
            }
        }
    }

    func hiccup() {
        for start in [19,51,144] where (start..<start+15).contains(frame) {
            let u=time(start,start+15),lip=socket(2,at:start),size:CGFloat=start==144 ? 1:0.68
            place(CGPoint(x:lip.x+8+13*u,y:lip.y+5+14*u),angle:-0.3,opacity:sin(.pi*u)) {
                let puff=NSBezierPath(ovalIn:CGRect(x:-4*size,y:-2.8*size,width:(8+7*u)*size,height:(5+4*u)*size))
                stroke(puff,0xd1ae87,1.25*(1-u))
            }
        }
    }

    func scratchMarks() {
        for start in [15,25,36,50,65] where (start..<start+9).contains(frame) {
            let pad=socket(0),u=time(start,start+9)
            place(CGPoint(x:pad.x-3,y:pad.y+2),angle:-0.4,opacity:sin(.pi*u)) {
                for j in 0..<2 {
                    let path=NSBezierPath(),x=CGFloat(j)*3-5
                    path.move(to:CGPoint(x:x,y:6+u*3))
                    path.quad(to:CGPoint(x:x-1.6,y:1+u*2),via:CGPoint(x:x-2.5,y:4))
                    stroke(path,0xb17e4b,1.15)
                }
            }
        }
    }

}
