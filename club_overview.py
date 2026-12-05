"""Read-only monthly finances and team coaching assignments for a managed club."""
from collections import Counter

from operation_progress import report

COACHING_KEYS = {
    'FITNESS': 'Fitness', 'GOALKEEPING': 'Goalkeeping',
    'DEFENDING_TACTICAL': 'DefenceTactical', 'DEFENDING_TECHNICAL': 'DefenceTechnical',
    'POSSESSION_TACTICAL': 'PossessionTactical', 'POSSESSION_TECHNICAL': 'PossessionTechnical',
    'ATTACKING_TACTICAL': 'AttackTactical', 'ATTACKING_TECHNICAL': 'AttackTechnical',
    'SET_PIECES': 'SetPieces',
}


def finance_months(rows, club_uid):
    selected = [row for row in rows if row.club_uid == club_uid]
    if len({r.month for r in selected}) != len(selected):
        raise ValueError('Ambiguous monthly finance rows')
    return [dict(month=r.month.isoformat(), income=r.total_income,
                 expenditure=r.total_expenditure, net=r.net,
                 transferSpend=r.net_transfers, wages=r.wage_bill)
            for r in sorted(selected, key=lambda x: x.month, reverse=True)]


def training_teams(rows, club_uid, team_ids):
    rows = [r for r in rows if r.club_uid == club_uid and r.team_id in team_ids]
    counts = Counter(r.team_id for r in rows)
    return [dict(teamId=r.team_id, assignments=None if r.coach_assignments is None else [
        dict(staffUid=a.staff_uid, personSelector=a.person_selector,
             categories=sorted({COACHING_KEYS[c.label.name] for c in a.categories
                                if c.label.name in COACHING_KEYS}))
        for a in r.coach_assignments
    ]) for r in rows if counts[r.team_id] == 1]


def read_club_overview(store, club_uid, kind, progress=None):
    if type(club_uid) is not int or kind not in ('finance', 'training'):
        raise ValueError('Invalid club overview request')
    result = dict(clubUid=club_uid, kind=kind, status='none')
    try:
        if club_uid not in {m.club_uid for m in store.save.managed_clubs()}:
            return result
        if kind == 'finance':
            report(progress, 10, 'Lettura dello storico finanziario')
            result['months'] = finance_months(store.save.finances(), club_uid)
            result['status'] = 'ready' if result['months'] else 'none'
        else:
            report(progress, 10, 'Lettura delle assegnazioni di allenamento')
            from staff_reader import read_my_staff
            club = next(c for c in store.save.clubs() if c.uid == club_uid)
            result['teams'] = training_teams(store.save.training(), club_uid, {t.team_id for t in club.teams})
            if result['teams']:
                staff = read_my_staff(store, club_uid, progress)
                result['staff'] = staff['staff']
                result['status'] = 'ready'
                if staff['status'] != 'ready':
                    result['error'] = staff.get('error')
        return result
    except Exception as exc:
        # Keep the existing club overview and save operations available.
        return dict(clubUid=club_uid, kind=kind, status='unavailable', error=str(exc))
