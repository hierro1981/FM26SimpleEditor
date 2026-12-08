"""Merge fmsave's readable FM27 candidate records without replacing known appointments."""
from collections import Counter, defaultdict

from staff_jobs import fm27_job_fields, preferred_jobs
from staff_reader import PERSONALITY, PREFERENCES, values
from staff_teams import team_fields


ATTRIBUTES = {
    'adaptability': 'adaptability', 'goalkeeping': 'coaching_goalkeeping',
    'judging_player_ability': 'judging_ability', 'judging_player_potential': 'judging_potential',
    'people_management': 'man_management', 'motivating': 'motivating', 'physiotherapy': 'physiotherapy',
    'tactical_knowledge': 'tactical_knowledge', 'attacking': 'coaching_attacking', 'defending': 'coaching_defending',
    'fitness': 'coaching_fitness', 'possession': 'coaching_possession', 'technical': 'coaching_technical',
    'tactical': 'coaching_tactical', 'analysing_data': 'analysing_data', 'sports_science': 'sports_science',
    'negotiating': 'negotiating', 'judging_staff_ability': 'judging_staff_ability', 'set_pieces': 'coaching_set_pieces',
    'authority': 'discipline', 'working_with_youngsters': 'working_with_youngsters', 'determination': 'determination',
}


def candidate_attributes(attributes):
    if attributes is None:
        return {}
    scaled = attributes.to_display_scale()
    # A zero raw rating is missing in the editor even when rounding yields one.
    return {target: getattr(scaled, source) for source, target in ATTRIBUTES.items()
            if isinstance(raw := getattr(attributes, source), int) and raw > 0
            and 1 <= getattr(scaled, source) <= 20}


def merge_candidates(rows, candidates, clubs, teams):
    by_uid = defaultdict(list)
    for row in rows:
        by_uid[row['uid']].append(row)
    counts = Counter(person.uid for person in candidates)
    replaced = set()
    additions_to_pool = []
    for candidate in candidates:
        if candidate.is_human_manager or counts[candidate.uid] != 1:
            continue
        existing = by_uid.get(candidate.uid, [])
        birth = candidate.birth_date.isoformat() if candidate.birth_date else None
        if any((row.get('id') is not None and candidate.unique_id is not None and row['id'] != candidate.unique_id)
               or (row.get('birth') is not None and birth is not None and row['birth'] != birth)
               for row in existing):
            continue
        preferences = preferred_jobs(candidate.job_ratings)
        attributes = candidate_attributes(candidate.attributes)
        free_agent = candidate.employment == 'free_agent' and not candidate.appointments
        if existing:
            for row in existing:
                row['jobPreferences'] = {**row.get('jobPreferences', {}), **preferences}
                row['attributes'] = {**attributes, **row.get('attributes', {})}
                if free_agent and row.get('noClubRecord') and not row.get('possibleBoardReference'):
                    row['employmentStatus'] = 'free_agent_inferred'
            # Keep current appointment rows and their contract/team provenance.
            if any(not row.get('noClubRecord') for row in existing) or not candidate.appointments:
                continue
        if not candidate.name:
            continue
        base = dict(uid=candidate.uid, id=candidate.unique_id, name=candidate.name, birth=birth,
                    age=candidate.age, nationId=candidate.nation_id, isHumanManager=False,
                    ca=candidate.ability.current if candidate.ability else None,
                    pa=candidate.ability.potential if candidate.ability else None,
                    attributes=attributes, personality=values(candidate.personality, PERSONALITY),
                    preferences=values(candidate.preferences, PREFERENCES), jobPreferences=preferences)
        if candidate.appointments:
            additions = []
            for a in candidate.appointments:
                club = clubs.get(a.club_uid)
                if club is None:
                    continue
                job = fm27_job_fields(a.job.raw if a.job is not None else None)
                additions.append(dict(base, clubUid=a.club_uid, clubName=a.club_name, teamId=a.team_id,
                    clubNationId=club.nation_id, clubReputation=club.reputation, hasContract=a.has_contract,
                    wage=a.wage, contractStart=a.contract_start.isoformat() if a.contract_start else None,
                    contractEnd=a.contract_end.isoformat() if a.contract_end else None,
                    **team_fields(a, teams, allow_role_team=True), **job))
            if additions:
                if existing:
                    replaced.add(candidate.uid)
                    prior = existing[0]
                    for addition in additions:
                        for key in ('retirementDate', 'reputation'):
                            if key in prior:
                                addition[key] = prior[key]
                        for key in ('attributes', 'preferences', 'jobPreferences'):
                            addition[key] = {**addition[key], **prior.get(key, {})}
                additions_to_pool.extend(additions)
        else:
            additions_to_pool.append(dict(base, clubUid=0, clubName='', hasContract=False, noClubRecord=True,
                                          employmentStatus='free_agent_inferred' if free_agent else 'unknown'))
    return [row for row in rows if row['uid'] not in replaced] + additions_to_pool
